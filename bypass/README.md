# Bypass — патчер региона Antigravity (L1)

> Собственная реализация локального патча, убирающего экран **«Antigravity
> недоступен в вашем регионе»** / **«Unable to verify account eligibility»** на
> Windows. Это **клиентский (L1)** обход: он правит только локальные бинарники и
> не трогает сетевую проверку по IP (L2) — её закрывает сам проект
> `antigravity-proxy` через прокси `AG_LS_PROXY`.

---

## 1. Что это и зачем

Antigravity показывает экран «недоступен в вашем регионе» **не потому, что так
решил сервер**, а потому, что сам клиент проверяет локальный флаг и решает, что
регион невалиден. Этот флаг хранится в скомпилированных Go-бинарниках:

| Файл | Кто это | Что показывает |
|---|---|---|
| `language_server.exe` | бэкенд Antigravity 2.0 / IDE | экран «Antigravity недоступен в вашем регионе» |
| `agy.exe` | бэкенд официального расширения **Google Antigravity** для VS Code | экран «Eligibility Check» / «Unable to verify account eligibility» |

Патч переписывает несколько байт машинного кода так, чтобы флаг всегда считался
`true` (`hasValidAuth = true`). Это **обратимо** (создаётся резервная копия) и
**не меняет размер файла** (замена байт одинаковой длины).

---

## 2. Два уровня блокировки: L1 и L2

Важно не путать их — решаются они по-разному:

| Уровень | Что это | Где живёт | Как решается |
|---|---|---|---|
| **L1** — локальный гейт | экран «регион недоступен» / «eligibility» | в бинарниках `language_server` / `agy` | **этот патчер** (правка байтов) |
| **L2** — сетевой гейт | `HTTP 400 "User location is not supported"` | на серверах Google, по IP | **прокси** (`antigravity-proxy` → Xray `127.0.0.1:10809` → `AG_LS_PROXY`) |

Вывод из диагностики проекта (`docs/NOTES.md`): L1 и L2 независимы. Можно
пропатчить L1, но без правильного выхода по IP запросы всё равно упрутся в L2
(`400`). И наоборот: прокси уберёт `400`, но без патча останется локальный экран.

---

## 3. Точные байтовые сигнатуры

Патчер ищет **байтовые сигнатуры** (а не фиксированные смещения — они меняются
между версиями Antigravity). Символ `?` = любой байт.

### 3.1 `language_server` (x86-64) — гейт `hasValidAuth`

Паттерн **контекстно-якорный**: сам по себе `cmp byte[rax+8],0; je` встречается в
бинарнике десятки раз, поэтому для уникальности берётся ещё и следующий за веткой
код. Меняются только первые 6 байт:

| | Байты | Ассемблер |
|---|---|---|
| **Ищет** | `80 78 08 00 74 ? 48 8B ? 24 ? ? ? ? 48 89 ? ?` | `cmp byte[rax+8],0 ; je … ; mov r64,[rsp+disp32] ; mov [r64+disp8],r64` |
| **Заменяет** (первые 6 байт) | `C6 40 08 01 90 90` | `mov byte ptr [rax+8], 1 ; nop ; nop` |

`80 78 08 00` — сравнение bool-поля `hasValidAuth` (`[rax+8]`) с `0` (false).
`C6 40 08 01` — запись `1` (true) в это же поле; `90 90` — два `nop` для
сохранения длины. Контекст (следующие 12 байт) не меняется и служит только для
точной локализации единственного места.

### 3.2 `agy` (x86-64) — гейт eligibility

Паттерн якорный (полная цепочка проверки до ветки «eligible»):

| | Байты | Ассемблер |
|---|---|---|
| **Ищет** | `48 85 C0 0F 84 ? ? ? ? 80 78 08 00 0F 85 ? ? ? ?` | `test rax,rax ; je … ; cmp byte[rax+8],0 ; jne …` |
| **Заменяет** (4 байта по смещению 9) | `48 85 C0 90` | `test rax, rax ; nop` |

`cmp byte[rax+8],0` заменяется на `test rax,rax ; nop`. Так как `rax` здесь
гарантированно не ноль, следующий `jne` всегда уводит выполнение в ветку
«eligible» (ошибка региона становится недостижимой).

### 3.3 `language_server` (x86-64) — гейт `ineligible` (rename)

Ошибка **«Your account is not eligible … not available in your location»**
включается полем `ineligible_tiers` / `ineligibleTiers`, которое присылает сервер.
Гейт закрывается переименованием литерала (одинаковая длина), из-за чего клиент
перестаёт «видеть» это поле в JSON-ответе:

| | Байты | Смысл |
|---|---|---|
| **Ищет** | `ineligible` (ASCII, все вхождения) | имя поля / JSON-тег |
| **Заменяет** | `inexigible` (та же длина) | «бессмысленное» имя |

> Сигнатуры 3.1–3.2 контекстно-якорные и на реальном `language_server.exe`
> находят ровно одну точку. Rename (3.3) переименовывает все вхождения
> `ineligible` (обычно ~30). Это подавляет сообщение «not eligible», но **не**
> отменяет серверную проверку по IP (`HTTP 400`): для реальных запросов нужен
> прокси (`antigravity-proxy`).

### 3.4 Архитектуры

Текущая версия реализует **x86-64** (стандартный Windows x64). ARM64 (Windows on
ARM) при желании добавляется отдельными сигнатурами в блок `$script:Signatures`
скрипта — структура таблицы это поддерживает (`Kind`, `Arch`, `Search`, `Mask`,
`Offset`, `Replace`, `Marker`).

---

## 4. Состав папки

| Файл | Назначение |
|---|---|
| `ag-region-bypass.ps1` | Основной патчер (PowerShell 5.1+, без сторонних зависимостей) |
| `ag-region-bypass.cmd` | Обёртка-лаунчер: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File …` |
| `README.md` | Эта документация |

---

## 5. Требования

- **Windows 10 / 11** (x64).
- **Windows PowerShell 5.1** (встроен в систему) или PowerShell 7+.
- Права на запись в файлы `language_server.exe` / `agy.exe`. Если Antigravity
  установлен в защищённый каталог — запускайте от **Администратора**.

Ничего дополнительно устанавливать не нужно.

---

## 6. Быстрый старт

```cmd
:: Интерактивное меню (статус целей + команды p/c/r/q)
ag-region-bypass.cmd

:: Только проверить статус (ничего не меняет)
ag-region-bypass.cmd --check

:: Применить патч
ag-region-bypass.cmd --patch

:: Откатить (восстановить из <файл>.orig)
ag-region-bypass.cmd --restore
```

Перед патчем **закройте Antigravity / VS Code**, чтобы бинарник не был занят.

---

## 7. CLI: полный справочник

```
ag-region-bypass.cmd [опции]                # без действия — интерактивное меню
ag-region-bypass.cmd --check  [--json]
ag-region-bypass.cmd --patch  [--json]
ag-region-bypass.cmd --restore [--json]
```

| Опция | Описание |
|---|---|
| `--check` | Только сканирование. Ничего не меняет. |
| `--patch` | Применить патч (создаёт `<файл>.orig` перед записью). |
| `--restore` | Восстановить оригинал из `<файл>.orig`. |
| `--path ФАЙЛ\|КАТАЛОГ` | Явно указать `language_server.exe` / `agy.exe` (файл или каталог). |
| `--kind KIND` | `all` \| `language_server` \| `agy` (по умолчанию `all`). Алиасы: `lang`/`ls`, `cli`. |
| `--json` | Машиночитаемый JSON одной строкой на **stdout**. |
| `--quiet`, `-q` | Минимум человекочитаемого вывода. |
| `--no-backup` | Не создавать `.orig`-копию. |
| `-h`, `--help` | Справка. |
| `-v`, `--version` | Версия. |

Флаги `--check` / `--patch` / `--restore` взаимоисключающие. Принимаются и
`-flag`, и `--flag` (важно для вызова через `powershell.exe -File`).

### Коды возврата

| Код | Значение |
|---|---|
| `0` | успех: пропатчено / уже пропатчено / восстановлено |
| `1` | ошибка: аргументы, файл не найден, нет прав, IO, целей нет |
| `2` | `stock` (`--check`): патч доступен, но ещё не применён |
| `3` | `unsupported`: сигнатура не распознана (неизвестная версия) |
| `4` | проверка после патча не прошла (файл откачен на `.orig`) |

---

## 8. JSON-контракт (для интеграции)

При `--json` на **stdout** выводится ровно одна строка JSON; человекочитаемые
сообщения при этом уходят в **stderr**, поэтому stdout можно парсить как есть.

### `--check --json`

```json
{"tool":"ag-region-bypass","version":"1.0.0","mode":"check","status":"stock",
 "targets":[{"kind":"language_server","arch":"x64",
             "path":"C:\\...\\language_server.exe","status":"stock","sites":1}]}
```

### `--patch --json`

```json
{"tool":"ag-region-bypass","version":"1.0.0","mode":"patch","status":"patched",
 "targets":[{"kind":"language_server","arch":"x64",
             "path":"C:\\...\\language_server.exe","status":"patched","sites":1,
             "backup":"C:\\...\\language_server.exe.orig"}]}
```

Поля:
- `status` (верхний уровень): `patched` | `stock` | `unsupported` | `missing` | `verify_failed` | `done`.
- `targets[].status`: `stock` | `patched` | `unsupported` | `restored` | `no_backup` | `verify_failed`.
- `targets[].sites`: число найденных/пропатченных точек.
- `targets[].backup`: путь к `.orig` (или `null`).

---

## 9. Интеграция из другой программы

Главное правило: вызывай `ag-region-bypass.cmd` (или напрямую
`powershell.exe -NoProfile -ExecutionPolicy Bypass -File ag-region-bypass.ps1 …`),
читай **stdout** для JSON и **exit code** для результата.

### 9.1 PowerShell

```powershell
$json = & ".\ag-region-bypass.cmd" --check --json
$code = $LASTEXITCODE
$r = $json | ConvertFrom-Json
if ($code -eq 2 -or $r.status -eq 'stock') {
    & ".\ag-region-bypass.cmd" --patch --json
    if ($LASTEXITCODE -eq 0) { Write-Host 'patched OK' }
}
```

### 9.2 C# (.NET Framework 4.x, как в `client/`)

```csharp
using System.Diagnostics;
using System.Text;

static (int ExitCode, string Stdout) Run(string args)
{
    var psi = new ProcessStartInfo
    {
        FileName = "powershell.exe",
        Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" +
                    @"C:\путь\к\bypass\ag-region-bypass.ps1" + "\" " + args,
        UseShellExecute = false,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        CreateNoWindow = true,
        StandardOutputEncoding = Encoding.UTF8,
        StandardErrorEncoding  = Encoding.UTF8,
    };
    using (var p = Process.Start(psi))
    {
        string o = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, o);
    }
}

// проверка статуса: 0 = patched, 2 = stock, 3 = unsupported
var (code, json) = Run("--check --json");
if (code == 2)                 // stock — патч доступен
    (code, json) = Run("--patch --json");
```

JSON-разбор в C# можно делать `System.Web.Script.Serialization.JavaScriptSerializer`
(входит в .NET Framework, требует ссылку на `System.Web.Extensions`) или любым
имеющимся парсером.

### 9.3 Python

```python
import subprocess, json, sys

def run(*args):
    r = subprocess.run(["ag-region-bypass.cmd", *args],
                       capture_output=True, text=True, encoding="utf-8")
    try:
        data = json.loads(r.stdout.strip())
    except Exception:
        data = None
    return r.returncode, data

code, data = run("--check", "--json")
if data and data["status"] == "stock":
    code, data = run("--patch", "--json")
    print("patched" if data and data["status"] == "patched" else "FAIL",
          file=sys.stderr)
sys.exit(code)
```

---

## 10. Автопоиск целей (без `--path`)

Патчер сам ищет стандартные пути установки:

- `%LOCALAPPDATA%\Programs\antigravity\resources\bin\language_server.exe`
- `%LOCALAPPDATA%\Programs\Antigravity\resources\bin\language_server.exe`
- `%LOCALAPPDATA%\Programs\Antigravity IDE\resources\bin\language_server.exe`
- `%USERPROFILE%\.gemini\bin\agy.exe`
- `%LOCALAPPDATA%\agy\bin\agy.exe`

Если файл в нестандартном месте — используйте `--path <файл|каталог>`.

---

## 11. Резервное копирование и откат

- Перед записью создаётся копия `<целевой_файл>.orig` (если её ещё нет).
- Повторный `--patch` **не перезаписывает** `.orig` и не портит файл
  (идемпотентно: уже пропатченный бинарник не трогается).
- `--restore` возвращает файл из `.orig`; при отсутствии копии пишет `no_backup`.
- `--no-backup` отключает создание копии (используйте осторожно).

---

## 12. Ограничения — что патч **НЕ** делает

Патч меняет только локальные бинарники и убирает **L1**-гейт. Серверные проверки
Google остаются:

| Ошибка | Причина | Решается |
|---|---|---|
| `HTTP 400 "User location is not supported"` | Google определил IP как запрещённый | прокси (L2), см. `antigravity-proxy` |
| `HTTP 403 SUBSCRIPTION_REQUIRED / "You do not have a valid license" (#3501)` | нет лицензии/подписки на аккаунте | аккаунт/подписка |
| `HTTP 429 RESOURCE_EXHAUSTED` | исчерпана квота | сброс данных / другой аккаунт |
| `HTTP 500` | ошибка на стороне Google | — |

Если после пропатченного L1 всё равно приходит `400` — проблема не в патче, а в
выходном IP (нужен резидентный прокси, см. `docs/NOTES.md`).

---

## 13. Диагностика / Troubleshooting

| Симптом | Причина / решение |
|---|---|
| `unsupported build` / exit `3` | Сигнатура не найдена. Версия Antigravity изменилась — обновите сигнатуры в `$script:Signatures`. |
| `Targets not found` / exit `1` | Бинарники не в стандартных путях. Укажите `--path`. |
| Ошибка записи «доступ запрещён» | Нужны права администратора (запустите консоль от админа). |
| Файл занят (`being used by another process`) | Закройте Antigravity / VS Code и повторите. |
| Кириллица/JSON «побит» при чтении | Скрипт сам ставит `[Console]::OutputEncoding = UTF8`. На стороне читателя используйте UTF-8 (`StandardOutputEncoding = UTF8`, `encoding="utf-8"`). |
| Правки в `.ps1` с кириллицей ломают парсинг | PowerShell 5.1 читает `.ps1` без BOM как ANSI. Сохраняйте `.ps1` в UTF-8 **с BOM** (см. `docs/NOTES.md`). В текущей версии кириллица — только в комментариях, поэтому это не критично. |

---

## 14. Связь с остальным проектом `antigravity-proxy`

```
 Antigravity / VS Code
        │  L1 (экран региона)          ← bypass/ (ag-region-bypass)
        ▼
 language_server.exe / agy.exe  ── пропатчен hasValidAuth=true
        │  L2 (IP-география)
        ▼
 127.0.0.1:10809 (Xray) → резидентный прокси → Google   ← клиент + agdns
```

- **`bypass/`** закрывает L1 (локальный гейт в Go-бинарниках).
- **`client/`** (Antigravity Proxy) закрывает L2 — поднимает Xray и запускает
  Antigravity с `AG_LS_PROXY=http://127.0.0.1:10809`.
- Оба компонента нужны вместе: патч без прокси упирается в `400`, прокси без
  патча оставляет локальный экран.

Интеграция с главным приложением реализована в `client/AntigravityProxy.cs`:
кнопка «Патч» вызывает `ag-region-bypass.ps1 --patch --json` и читает JSON и
exit code (см. раздел 9.2).

---

## 15. Лицензия и источники

- Код `ag-region-bypass.ps1` написан в рамках проекта и распространяется под
  [MIT License](../LICENSE), как и весь `antigravity-proxy`.
- Техника (байтовые сигнатуры `hasValidAuth`/eligibility) — общеизвестный метод
  локализации проверок региона в Go-бинарниках.

> Проект не связан с Google. Используйте на свой страх и риск, в соответствии с
> условиями использования сервиса.
