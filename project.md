# Antigravity Proxy — полная документация проекта

**Antigravity Proxy** — кроссплатформенный инструмент (Windows + Android) для маршрутизации трафика **Antigravity**, **Gemini**, **Google AI Studio**, **OpenCode**, **Telegram** и любых других приложений через внешний HTTP/SOCKS5-прокси: как точечно (выбранные программы), так и в режиме системного VPN (TUN).

- **Репозиторий:** https://github.com/dz633187-star/antigravity-proxy
- **Актуальная версия:** Windows-клиент `v1.6.0` ([client/version.json](client/version.json)), Android-приложение `v1.0.0` ([android/app/build.gradle.kts](android/app/build.gradle.kts))
- **Лицензия:** MIT ([LICENSE](LICENSE))

---

## Содержание

1. [Зачем нужен проект и как устроена сеть](#1-зачем-нужен-проект-и-как-устроена-сеть)
2. [Структура репозитория](#2-структура-репозитория)
3. [Windows-клиент (`client/`)](#3-windows-клиент-client)
4. [Android-приложение (`android/`)](#4-android-приложение-android)
5. [AGDNS (`agdns/`) и вспомогательные скрипты (`tools/`)](#5-agdns-agdns-и-вспомогательные-скрипты-tools)
6. [Система обновлений: как работает и как обновлять](#6-система-обновлений-как-работает-и-как-обновлять)
7. [Сборка проекта из исходников](#7-сборка-проекта-из-исходников)
8. [Git и публикация релизов (GitHub Releases + ProjHub)](#8-git-и-публикация-релизов-github-releases--projhub)
9. [Что делать, если что-то не работает (Troubleshooting)](#9-что-делать-если-что-то-не-работает-troubleshooting)

---

## 1. Зачем нужен проект и как устроена сеть

При работе с сервисами Google AI / Antigravity из РФ возникают сразу несколько сетевых проблем (подробнее в [docs/NOTES.md](docs/NOTES.md)):

1. **Подмена DNS провайдером:** домены вроде `cloudcode-pa.googleapis.com` могут резолвиться в заглушки (`127.x.x.x`).
2. **Конфликты с AGUnlocker:** анлокер прописывает NRPT-правила на `127.0.0.53` (`ag_dns`) и перезаписывает `AG_LS_PROXY`, ломая работу собственного прокси.
3. **Гео- и IP-фильтрация:** датацентровые адреса (VPS, Cloudflare) часто получают `400 User location is not supported`, поэтому на выходе требуется резидентный/чистый зарубежный HTTP или SOCKS5-прокси.
4. **QUIC (UDP/443):** браузеры и клиенты по `Alt-Svc: h3` переключаются на UDP, который не проходит через обычный HTTP-прокси.

### Схема работы на Windows

```text
Antigravity / AI Studio / Telegram / OpenCode / Другие программы
   │
   ├── Точечный запуск (переменные окружения / флаги / tg://socks)
   ├── Умный PAC-сервер (127.0.0.1:10810..10819 — только домены Google Auth / AI)
   ├── Системный прокси Windows (WinINet -> 127.0.0.1:10809)
   └── Системный TUN VPN (интерфейс AntigravityTUN 172.19.0.1/30 через wintun.dll)
   │
   ▼
Локальное ядро Xray-core (%LocalAppData%\XrayNL\xray.exe)
   ├── 127.0.0.1:10809 (HTTP inbound)
   └── 127.0.0.1:10808 (SOCKS5 inbound, TCP + UDP)
   │
   ▼
Внешний прокси-сервер (HTTP или SOCKS5, с авторизацией или без)
   │
   ▼
Google Cloud / Antigravity / AI Studio / Gemini / APIs
```

### Схема работы на Android

```text
Выбранные приложения (split tunneling) ИЛИ весь трафик устройства (routeAllApps)
   │
   ▼
ProxyVpnService (tun0: 10.10.10.2/30, MTU 8500, DNS 8.8.8.8 / 1.1.1.1)
   │
   ▼
Нативный движок hev-socks5-tunnel.aar (TProxyService)
   ├── Если профиль SOCKS5 ──► прямой SOCKS5 к внешнему серверу
   └── Если профиль HTTP   ──► LocalHttpToSocksBridge (127.0.0.1:<port>)
                                  ├── TCP CONNECT -> HTTP CONNECT + Proxy-Authorization
                                  └── UDP/53 DNS  -> TTL-кэш -> DoH (1.1.1.1 / 8.8.8.8) через HTTP CONNECT
```

---

## 2. Структура репозитория

| Путь | Назначение |
|---|---|
| `client/AntigravityProxy.cs` | Исходный код Windows-клиента (C# .NET Framework 4.x, WinForms с кастомными контролами `UiCard`, `UiButton`, `UiComboBox`, `UiInput`, `UiListBox`, `UiStatusDot`). |
| `client/Installer.cs` | Исходный код самодостаточного установщика `AntigravityProxySetup.exe`. |
| `client/Uninstall.cs` | Исходный код деинсталлятора `Uninstall.exe`. |
| `client/build.cmd` | Скрипт компиляции всех 3 `.exe` через системный `csc.exe`. |
| `client/version.json` | Метаданные актуального релиза для автообновления (`version`, `downloadUrl`, `notes`). |
| `client/AntigravityProxy.exe`, `AntigravityProxySetup.exe`, `Uninstall.exe`, `AntigravityProxy.ico` | Собранные исполняемые файлы и иконка приложения. |
| `client/install-app.ps1` | Тихий PowerShell-установщик (копирование, ACL `icacls`, ярлыки, запись в реестр удаления). |
| `client/AntigravityProxy.ps1`, `Antigravity Auto.cmd`, `Antigravity Proxy.cmd`, `Antigravity Proxy.vbs`, `Antigravity NL.cmd`, `antigravity-nl.ps1` | Наследуемые PowerShell/CMD/VBS-скрипты запуска (поддерживаются для обратной совместимости). |
| `android/` | Android-проект (Kotlin + Jetpack Compose, Gradle `8.14.3`). |
| `android/app/src/main/java/com/antigravity/proxy/MainActivity.kt` | Весь Compose UI (вкладки «Главная», «Приложения», «Прокси», диалог профиля, кэш иконок `AppIconCache`). |
| `android/app/src/main/java/com/antigravity/proxy/ui/Theme.kt`, `LiquidGlass.kt` | Палитры и компоненты в стиле Liquid Glass (отключение пульсации в простое). |
| `android/app/src/main/java/com/antigravity/proxy/data/Models.kt`, `SettingsStore.kt` | Модели профилей/настроек и хранение JSON в `SharedPreferences`. |
| `android/app/src/main/java/com/antigravity/proxy/vpn/ProxyVpnService.kt`, `ProxyTileService.kt` | Android `VpnService` + нативный `hev-socks5-tunnel.aar` и плитка быстрых настроек Quick Settings. |
| `android/app/src/main/java/com/antigravity/proxy/net/LocalHttpToSocksBridge.kt`, `ProxyTester.kt` | Локальный SOCKS5→HTTP мост с DoH-резолвером и TTL-кэшем, тестер IP/пинга/скорости. |
| `android/AntigravityProxy-android.apk` | Готовый отладочный APK, дублируется в GitHub Releases. |
| `agdns/` | Опциональный локальный Python DoH DNS-сервер (`agdns.py`) на порт `53` с автоустановкой задачи и `watchdog.ps1`. |
| `tools/` | Скрипты ручной диагностики и правил Firewall (`diag.ps1`, `block-quic.ps1`, `block-direct.ps1`, `unblock-direct.ps1`, `enable-log.ps1`). |
| `docs/NOTES.md`, `docs/img/` | Хронология диагностики сети в РФ и скриншоты интерфейса. |
| `README.md`, `LICENSE`, `project.md`, `.gitignore` | Описание проекта, лицензия MIT, текущая полная документация и исключения Git. |

---

## 3. Windows-клиент (`client/`)

### 3.1. Установка и хранение данных
- **Через инсталлятор (`AntigravityProxySetup.exe`):**
  1. Закрывает запущенный `AntigravityProxy.exe` (не трогая `xray.exe`).
  2. Распаковывает встроенные ресурсы (`AntigravityProxy.exe`, `Uninstall.exe`, `AntigravityProxy.ico`) в выбранную папку (по умолчанию `%LocalAppData%\AntigravityProxy`).
  3. Выдаёт права `*S-1-1-0:(OI)(CI)F` через `icacls.exe` на папку установки и `%LocalAppData%\XrayNL`, чтобы избежать ошибок доступа к `config.json`.
  4. Создаёт ярлыки (Рабочий стол, меню «Пуск», панель задач) и регистрирует приложение в `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\AntigravityProxy`.
- **Портативно:** достаточно запустить `AntigravityProxy.exe` напрямую.
- **Удаление:** через стандартные «Параметры Windows → Приложения» либо запуском `Uninstall.exe` (позволяет выбрать, удалять ли настройки/профиль браузера и останавливать ли `xray.exe`).

**Системные пути Windows:**
- Настройки и профили: `%LocalAppData%\AntigravityProxy\settings.json`
- Профиль изолированного браузера: `%LocalAppData%\AntigravityProxy\BrowserProfile`
- Конфиг и ядро Xray: `%LocalAppData%\XrayNL\config.json`, `xray.exe`, `wintun.dll`
- Лог-файл приложения: `%TEMP%\antigravity-proxy.log`

### 3.2. Вкладки и функции интерфейса

#### Вкладка «Главная»
- **Активный узел:** отображает состояние `127.0.0.1:10809`, внешний IP, страну/город, пинг и профиль.
  - **«Обновить»** (или **«Скачать Xray»**, если `xray.exe` ещё не установлен) — проверяет порт и выходной IP или загружает `Xray-windows-64.zip` с GitHub (с фолбэком через настроенный HTTP-прокси).
  - **«Скорость»** — замеряет реальную скорость загрузки (Мбит/с) и пинг с `https://speed.cloudflare.com/__down?bytes=1048576` без кэширования.
  - **Выпадающий список профилей** — мгновенное переключение активного прокси с перезаписью `config.json` и перезапуском `xray.exe`.
- **Быстрый запуск (настраивается кнопкой «Настроить» → `CustomizeHomeDialog`):**
  - **Запустить Antigravity:** ищет установленный `Antigravity.exe` / `Antigravity IDE.exe`, при необходимости поднимает Xray, мягко перезапускает процесс `Antigravity` и запускает его с переменными `AG_LS_PROXY`, `HTTP_PROXY`, `HTTPS_PROXY`, `ALL_PROXY`, `NO_PROXY` в обоих регистрах.
  - **Совместимость с Obsidian Prism и плагинами на CDP:** `AppCore.GetAntigravityLaunchArgs()` считывает аргументы из ярлыков `Antigravity.lnk` / `Antigravity IDE.lnk`, а при обнаружении **Obsidian Prism** (`%LocalAppData%\obsidian-prism`, `~\.gemini\config\plugins\obsidian-prism` или процесса `obsidian-prism-watcher`) автоматически добавляет `--remote-debugging-port=0`, чтобы Prism мог подключиться к процессу Antigravity. (То же реализовано в `AntigravityProxy.ps1` и `antigravity-nl.ps1`.)
  - **AI Studio (Web):** запускает Chrome/Edge с `--proxy-server=http://127.0.0.1:10809` в отдельном профиле `BrowserProfile` и открывает `https://aistudio.google.com/`.
  - **Telegram (SOCKS5):** запускает Telegram Desktop со ссылкой `tg://socks?server=127.0.0.1&port=10808` (поддержка TCP + UDP звонков).
  - **OpenCode GUI / CLI:** запускает с прокси-переменными окружения.
  - Через **«Настроить»** можно менять порядок кнопок, скрывать/показывать их, делать акцентными, добавлять свои программы и скрывать/показывать карточку патча.
- **Системная панель и патч:**
  - **Самописный патч региона (`bypass/ag-region-bypass.ps1`):** встроен в `AntigravityProxy.exe` и `AntigravityProxySetup.exe`; при нажатии кнопки «Патч» перезапускает Antigravity при необходимости, применяет контекстно-якорный патч к `language_server.exe` / `agy.exe` (создавая резервную копию `.orig`) и проверяет результат по JSON и коду возврата.
  - **«Системный прокси»:** включает или отключает WinINet-прокси `127.0.0.1:10809` в `HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings` и уведомляет Windows (`InternetSetOption`). При выключении чистит устаревшие локальные переменные окружения и включает PAC для входа Google (если включена соответствующая настройка).
  - **«VPN на всё» (TUN):** системное туннелирование всего ПК через `AntigravityTUN`.

#### Вкладка «Приложения»
- Запуск любого `.exe`, `.cmd`, `.bat` с прокси-переменными окружения и опциональным флагом `--proxy-server=http://127.0.0.1:10809` (для Chromium/Electron-приложений).
- Список сохранённых программ (`customApps` в `settings.json`), запуск двойным кликом, закрепление на главный экран (`homeButtons`).

#### Вкладка «Сервисы»
Живая диагностика всех компонентов:
- `Локальный Xray (HTTP :10809)` + PID и кнопка «Перезапуск» / «Скачать Xray».
- `Локальный Xray (SOCKS5 :10808)` (TCP + UDP).
- `Системный прокси Windows` (включая обнаружение стороннего прокси).
- `Браузер для входа (Google PAC)` (активен при выключенном системном прокси).
- `AGDNS (Локальный DoH :53)`.
- `Патч Antigravity` (`language_server.exe`).
- `VPN на всё (TUN)`.
- **Активные процессы:** `Antigravity`, `language_server`, `Telegram`, `OpenCode`.
- **Обнаружение конфликтов:** если найден запущенный `ag_dns` (AGUnlocker) — кнопка **«Остановить»** (отключает задачи `AG Unlocker Watchdog`, `AG Unlocker DNS` и процесс `ag_dns`); если найдены глобальные переменные окружения пользователя (`HTTP_PROXY`, `HTTPS_PROXY`, `ALL_PROXY`) — кнопка **«Очистить Env»**.

#### Встроенные панели «Настройки» (шестерёнка) и «Отладка»
- Создание, редактирование, удаление и выбор активного профиля прокси (`HTTP` / `SOCKS5`).
- Прямая проверка узла («Проверить соединение») без затрагивания текущего рабочего Xray (для HTTP: выходной IP, страна, город, пинг и скорость; для SOCKS5: проверка рукопожатия и авторизации).
- Переключатели:
  - *«Проверять обновления автоматически при запуске»* (`autoCheckUpdates`, по умолчанию `true`).
  - *«Проксировать вход в Google в браузере (PAC для Auth)»* (`authBrowserProxy`, по умолчанию `true`).
- Переключение тёмной и светлой темы (кнопка Солнце/Луна в шапке, с нативной окраской заголовка окна через `DwmSetWindowAttribute`).
- **«Отладка»:** собирает полный диагностический отчёт с маскировкой паролей (`BuildDiagnosticsReport`) для копирования или открытия папки `XrayNL`.

### 3.3. Как работает режим «VPN на всё (TUN)»
1. При нажатии **«VPN на всё»**, если клиент запущен без прав администратора, он перезапускает сам себя через UAC (`Verb = "runas"`, аргумент `--enable-tun`) и закрывает не-админский экземпляр.
2. Требует наличие `wintun.dll` рядом с `xray.exe` (в `%LocalAppData%\XrayNL\`).
3. `WriteXrayConfig` добавляет `tun-in` (`AntigravityTUN`, MTU `1500`, `172.19.0.1/30`, `autoSystemRoutingTable: ["0.0.0.0/0"]`, `autoOutboundsInterface: "auto"`), встроенный DNS `tcp://1.1.1.1` / `tcp://8.8.8.8` для перехвата порта `53`, блокировку UDP/443 (QUIC) при HTTP-апстриме и прямые маршруты (`direct`) для частных подсетей и IP самого прокси-сервера (защита от петли маршрутизации).
4. При выключении кнопки или закрытии программы (`DisableTunOnExit`) автоматически возвращает обычный конфиг Xray без TUN и перезапускает Xray.

### 3.4. Как работает умный PAC-сервер (`PacServer`)
- Поднимается на первом свободном локальном порту `10810..10819` и отдаёт скрипт по `http://127.0.0.1:<port>/agproxy.pac`.
- Прописывается в `AutoConfigURL` (реестр WinINet) **только** когда включена настройка `authBrowserProxy` и **выключен** полный системный прокси (при этом не затирает чужой сторонний PAC).
- Возвращает `PROXY 127.0.0.1:10809; DIRECT` только для доменов входа Google и сервисов AI/Antigravity (`accounts.google.com`, `oauth2.googleapis.com`, `antigravity.google`, `aistudio.google.com`, `gemini.google.com`, `cloudcode-pa.googleapis.com` и др.), оставляя весь остальной трафик браузера прямым (`DIRECT`).
- При закрытии приложения удаляет свой `AutoConfigURL` и останавливает слушатель (`StopAndCleanup`).

### 3.5. Оптимизации производительности и надёжности на Windows
- **`UiFonts`:** все используемые шрифты кэшируются статически — нет утечки GDI-дескрипторов при переключении вкладок и перерисовке `UiListBox`.
- **`_patchCache` в `TestPatched`:** результат сканирования `language_server.exe` кэшируется по `(путь, размер, LastWriteTimeUtc)`, исключая повторное чтение 50–150 МБ бинарника.
- **Оптимизированный `CollectServices()`:** порты `10809`, `10808`, `53` проверяются параллельно (`Task.WhenAll`), а список процессов снимается за один вызов `Process.GetProcesses()` с освобождением каждого `Process` в `finally`.
- **Без дедлока `stderr` у Xray:** `RestartXray()` читает `stderr` асинхронно через `ErrorDataReceived` + `BeginErrorReadLine()` в ограниченный буфер (до 2048 символов).
- **Неблокирующий запуск Antigravity:** перезапуск и пауза ожидания перед `StartWithProxyEnv` вынесены из UI-потока в `async`/`Task.Run`.

---

## 4. Android-приложение (`android/`)

### 4.1. Стек и структура
- **Пакет:** `com.antigravity.proxy`, `versionName = "1.0.0"`, `minSdk = 29` (Android 10+), `targetSdk = 35`, `compileSdk = 36`.
- **UI:** Kotlin + Jetpack Compose (Material 3), дизайн **Liquid Glass** (анимированный фон с градиентом и орбами, полупрозрачные карточки, кнопка-сфера подключения, тёмная и светлая тема).
- **Вкладки:**
  1. **Главная:** кнопка включения/выключения VPN (`LiquidPowerOrb`), статус и счётчики трафика `↓ / ↑`, активный профиль и кнопка замера скорости/выходного IP, переключатель режима маршрутизации (**«Выбранные»** / **«VPN на всё»**), чипы быстрого запуска выбранных приложений.
  2. **Приложения:** поиск по всем установленным приложениям (разрешение `QUERY_ALL_PACKAGES`), фильтры («Основные», «Выбранные», «Все»), быстрые пресеты (`Gemini`, `Google`, `Chrome`, `ChatGPT`, `Claude`, `Telegram`; по умолчанию автовыбор `Gemini`, `Google`, `Chrome`), баннер быстрого перезапуска активного VPN при изменении списка.
  3. **Прокси:** добавление, редактирование, удаление и выбор активного профиля (`HTTP` / `SOCKS5`, хост, порт, логин/пароль) с проверкой соединения прямо в диалоге.
- **Плитка Quick Settings (`ProxyTileService`):** позволяет включать/выключать VPN прямо из шторки уведомлений Android (при необходимости запрашивает разрешение `VpnService.prepare` через открытие `MainActivity`).

### 4.2. Сетевая архитектура на Android
- **`ProxyVpnService`:** Foreground-сервис с типом `specialUse`, создаёт `tun0` (`10.10.10.2/30`, MTU `8500`, маршрут `0.0.0.0/0`, DNS `8.8.8.8` / `1.1.1.1`) и передаёт файловый дескриптор в нативный `hev-socks5-tunnel.aar` (`TProxyService`).
  - При `routeAllApps = false`: добавляет разрешённые пакеты через `addAllowedApplication(pkg)`.
  - При `routeAllApps = true`: туннелирует все приложения устройства, исключая только само `com.antigravity.proxy` через `addDisallowedApplication(packageName)`.
- **`LocalHttpToSocksBridge`:** при протоколе **HTTP** поднимает локальный SOCKS5-сервер на `127.0.0.1:<случайный порт>`:
  - TCP-подключения проксируются через `HTTP CONNECT` с предвычисленным заголовком `Proxy-Authorization: Basic ...` и корутинным пайпингом в `CoroutineScope`.
  - UDP/53 DNS-запросы (`UDP ASSOCIATE`) преобразуются в **DNS-over-HTTPS** (`POST /dns-query` на `1.1.1.1` / `8.8.8.8` поверх `Socket` + `HTTP CONNECT` + `SSLSocket`) с потокобезопасным **LRU TTL-кэшем** до 256 записей (TTL зажат в пределах `30..600` с).
- **`ProxyTester`:** тестирует профили (SOCKS5-рукопожатие + `ipinfo.io` / `ip-api.com` / `api.ipify.org` + замер скорости через `speed.cloudflare.com`) с гарантированным закрытием `HttpURLConnection` и сбросом `Authenticator` в `finally`.
- **UI-оптимизации:** кэширование растрированных иконок в `AppIconCache` (`LruCache<String, ImageBitmap>(128)`), мемоизация списков и отключение бесконечной пульсации `LiquidPowerOrb` в состоянии простоя/ошибки.

---

## 5. AGDNS (`agdns/`) и вспомогательные скрипты (`tools/`)

### 5.1. Локальный DoH-резолвер (`agdns/`)
Создавался на раннем этапе диагностики (до перехода на проксирование через Xray). В текущей схеме с Xray-прокси и TUN необязателен, но отслеживается во вкладке «Сервисы» на порту `53`.
- `agdns/agdns.py` — DoH-сервер на стандартной библиотеке Python 3.8+ (`dns.google`, `cloudflare-dns.com`, `dns.adguard-dns.com` по IP, отбрасывание заглушек `127.0.0.0/8` и `0.0.0.0`, кэш TTL 30–3600 с).
- `install.cmd` / `install.ps1` — установка в `C:\ProgramData\AGDNS`, задачи планировщика `AGDNS` и `AGDNS-Watchdog` (каждые 5 мин).
- `check.cmd` / `check.ps1` — проверка работы `127.0.0.1:53` и резолва доменов Google.
- `uninstall.cmd` / `uninstall.ps1` — полный откат DNS из `dns-backup.json` и удаление задач.

### 5.2. Утилиты отладки (`tools/`)
- `tools/diag.ps1` — быстрая консольная проверка порта `10809`, выходного IP, ответа `daily-cloudcode-pa.googleapis.com`, состояния задач AGUnlocker и подключений `language_server.exe` к `:10809`.
- `tools/block-quic.ps1` — добавляет правила Windows Firewall (`AGDNS-NoQUIC-*`) на блокировку исходящего UDP/443 для `Antigravity.exe` и `language_server.exe`.
- `tools/block-direct.ps1` / `tools/unblock-direct.ps1` — добавляет/удаляет правила `AGDNS-NoDirect-*` (блокировка прямого TCP/443 для проверки, что весь трафик идёт строго через прокси).
- `tools/enable-log.ps1` — включает `access.log` и `loglevel = info` в `%LocalAppData%\XrayNL\config.json`.

---

## 6. Система обновлений: как работает и как обновлять

### 6.1. Как работает автообновление в Windows-клиенте
Проверка выполняется при старте приложения (через 2.5 с, если включено `autoCheckUpdates`) либо вручную кнопкой **«Проверить обновления»** во вкладке **«Сервисы»** (а также через пункт контекстного меню в трее).

**Двухэтапный алгоритм `AppCore.CheckForUpdates()`:**
1. Запрашивает GitHub Releases API:
   `https://api.github.com/repos/dz633187-star/antigravity-proxy/releases/latest`
   Извлекает `tag_name`, ищет ассет `AntigravityProxy.exe` и описание релиза `body`.
2. Дополнительно проверяет `client/version.json` напрямую из ветки `main`:
   `https://raw.githubusercontent.com/dz633187-star/antigravity-proxy/main/client/version.json?t=<ticks>`
   Это позволяет подхватить обновление, даже если обновили `version.json` и бинарник в `main` без создания релиза.
3. Оба запроса идут через `FetchTextWithFallback`: сначала напрямую, а при сетевой ошибке (например, блокировке) — автоматически через локальный HTTP-прокси `127.0.0.1:10809`.
4. Если найденная версия строго больше `AppCore.AppVersion` — в шапке появляется кнопка **`vX.Y.Z`** (а если окно свёрнуто в трей — всплывает уведомление).

**Бесшовная установка `AppCore.DownloadAndApplyUpdate()`:**
1. Скачивает новый exe во временный файл `AntigravityProxy.exe.new` рядом с текущим exe (также с фолбэком через `127.0.0.1:10809`).
2. Проверяет размер (`>= 30 000` байт) и PE-сигнатуру (`MZ` / `0x4D 0x5A`).
3. Запускает скрытый `cmd.exe`:
   `/c ping 127.0.0.1 -n 3 > nul & move /y "<staged>" "<current>" & start "" "<current>"`
4. Завершает старый процесс `AntigravityProxy.exe`. **Локальный `xray.exe` при этом не останавливается** — интернет-соединение и проксируемые программы продолжают работать без обрыва.

> **Важно для разработчика:** при запуске в режиме TUN (`TunEnabled = true`) закрытие приложения при обновлении вызывает `DisableTunOnExit` (откатывает Xray в обычный режим без TUN). После перезапуска нового exe пользователь при необходимости снова нажимает «VPN на всё».
> Также `AntigravityProxySetup.exe` не перезаписывается автообновлением — автообновление заменяет сам `AntigravityProxy.exe`.

### 6.2. Обновление Xray-core (`xray.exe`)
- Если `xray.exe` отсутствует, клиент автоматически предлагает скачать его кнопкой **«Скачать Xray»**.
- `AppCore.DownloadXray()` качает `https://github.com/XTLS/Xray-core/releases/latest/download/Xray-windows-64.zip` (напрямую или через HTTP-прокси), достаёт из архива `xray.exe` и сохраняет в `%LocalAppData%\XrayNL\xray.exe`.
- Чтобы вручную обновить Xray до новой версии, достаточно остановить процесс `xray.exe` (или нажать выход), заменить `%LocalAppData%\XrayNL\xray.exe` и перезапустить службу во вкладке «Сервисы».

### 6.3. Обновление Android-приложения
- В Android-приложении нет встроенного автообновлятора — обновление происходит установкой свежего `AntigravityProxy-android.apk` поверх установленного приложения (скачивается из [GitHub Releases](https://github.com/dz633187-star/antigravity-proxy/releases) или с сервера **ProjHub**).

### 6.4. Чеклист выпуска новой версии (для разработчика)
При подготовке нового релиза `vX.Y.Z` обновите версию во всех местах:
1. [client/AntigravityProxy.cs](client/AntigravityProxy.cs): `public const string AppVersion = "X.Y.Z";`
2. [client/Installer.cs](client/Installer.cs): `Text = "Установка Antigravity Proxy vX.Y.Z";` (и при необходимости `DisplayVersion` в `RegisterUninstall`).
3. [client/version.json](client/version.json): поля `"version"`, `"downloadUrl"` (`.../releases/download/vX.Y.Z/AntigravityProxy.exe`), `"notes"`.
4. При изменениях в Android — [android/app/build.gradle.kts](android/app/build.gradle.kts): увеличить `versionCode` и обновить `versionName`.
5. [project.md](project.md): актуальная версия в шапке.
6. Пересобрать Windows (и при необходимости Android), закоммитить, поставить тег, запушить и создать релиз (см. разделы 7 и 8).

---

## 7. Сборка проекта из исходников

### 7.1. Сборка Windows-клиента
Visual Studio не требуется — используется встроенный компилятор .NET Framework 4.x (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`):

```cmd
cd client
build.cmd
```

Скрипт компилирует 3 файла:
1. `client\AntigravityProxy.exe`
2. `client\Uninstall.exe`
3. `client\AntigravityProxySetup.exe` (со встроенными ресурсами `AntigravityProxy.exe`, `Uninstall.exe`, `AntigravityProxy.ico`)

> **Важное ограничение компилятора (`csc.exe` C# 5.0):** в `AntigravityProxy.cs`, `Installer.cs` и `Uninstall.cs` **нельзя** использовать синтаксис C# 6+ (`$"..."` интерполяцию строк, `?.`, `=>` для свойств/методов, `out var`, `nameof`, инициализаторы автосвойств) и нельзя использовать `dynamic` в `AntigravityProxy.cs` (он компилируется без ссылки на `Microsoft.CSharp.dll`).

### 7.2. Сборка Android APK
Используется Gradle `8.14.3` и JDK 17+ / 21 (в `android/gradle.properties` включён `android.overridePathCheck=true` из-за кириллицы в пути проекта):

```powershell
# Если gradle есть в PATH:
gradle -p android assembleDebug

# Или явным путём к обёртке Gradle 8.14.3:
& "$env:USERPROFILE\.gradle\wrapper\dists\gradle-8.14.3-all\10utluxaxniiv4wxiphsi49nj\gradle-8.14.3\bin\gradle.bat" -p android assembleDebug

# Копирование собранного APK в корень android/:
Copy-Item "android\app\build\outputs\apk\debug\app-debug.apk" "android\AntigravityProxy-android.apk" -Force
```

---

## 8. Git и публикация релизов (GitHub Releases + ProjHub)

### 8.1. Правила работы с Git
- **Основная ветка:** `main` (`origin` → `https://github.com/dz633187-star/antigravity-proxy.git`).
- **Теги:** аннотированные теги вида `vX.Y.Z` (история: `v1.3.4` … `v1.5.2`, `v1.6.0`).
- **Безопасность:** в репозитории не должно быть личных прокси, паролей и токенов. `.gitignore` исключает `*.log`, `config.local.json`, `client/config.json`, `*.secret`, `*.bak`. Пользовательский `settings.json` хранится вне репозитория (`%LocalAppData%\AntigravityProxy\`).
- **Кодировки файлов (см. [docs/NOTES.md](docs/NOTES.md)):**
  - `.ps1`-скрипты для PowerShell 5.1 сохранять в **UTF-8 с BOM** (иначе кириллица ломается при парсинге).
  - JSON-конфиги для Xray (`config.json`) сохранять в **UTF-8 без BOM** (Xray падает на `\ufeff`).

### 8.2. Нюанс с прокси в терминале (HTTP 403 на GitHub / недоступность локального ProjHub)
Если в терминале унаследованы переменные `HTTP_PROXY` / `HTTPS_PROXY` / `ALL_PROXY=http://127.0.0.1:10809`, запросы через прокси к GitHub API могут получать `403 Forbidden`, а запросы к локальному серверу ProjHub (`http://192.168.1.25:8090`) пойдут через внешний прокси вместо локальной сети.

**Перед командами `git push`, `gh` и `projhub_cli.py` в PowerShell очищайте переменные окружения прокси для текущей сессии:**
```powershell
Remove-Item Env:HTTP_PROXY,Env:HTTPS_PROXY,Env:ALL_PROXY,Env:http_proxy,Env:https_proxy,Env:all_proxy -ErrorAction SilentlyContinue
```
Для `gh` также рекомендуется явно указывать `-R dz633187-star/antigravity-proxy`.

### 8.3. Пошаговая публикация в GitHub Releases
```powershell
Remove-Item Env:HTTP_PROXY,Env:HTTPS_PROXY,Env:ALL_PROXY,Env:http_proxy,Env:https_proxy,Env:all_proxy -ErrorAction SilentlyContinue

# 1. Проверка статуса и коммит
git status --short
git add <нужные файлы>
git commit -m "vX.Y.Z: Краткое описание релиза"

# 2. Аннотированный тег и отправка в GitHub
git tag -a vX.Y.Z -m "Antigravity Proxy vX.Y.Z"
git push origin main
git push origin vX.Y.Z

# 3. Создание релиза с бинарниками Windows и Android
gh release create vX.Y.Z -R dz633187-star/antigravity-proxy `
  --title "Antigravity Proxy vX.Y.Z" `
  --notes-file "release-notes.md" `
  "client/AntigravityProxy.exe" `
  "client/AntigravityProxySetup.exe" `
  "client/Uninstall.exe" `
  "android/AntigravityProxy-android.apk"

# 4. Проверка
gh release view vX.Y.Z -R dz633187-star/antigravity-proxy --json tagName,name,url,assets
```

### 8.4. Публикация в ProjHub
Внутренний проект в менеджере проектов **ProjHub** (`http://192.168.1.25:8090`): **`Antigravity proxy`** (ID: `proj-5d57635d`).

```powershell
Remove-Item Env:HTTP_PROXY,Env:HTTPS_PROXY,Env:ALL_PROXY,Env:http_proxy,Env:https_proxy,Env:all_proxy -ErrorAction SilentlyContinue

# Загрузка Windows-установщика
python "C:\Users\Дима\.gemini\config\skills\projhub\scripts\projhub_cli.py" upload-release `
  --project-id proj-5d57635d `
  --file "client\AntigravityProxySetup.exe" `
  --version "vX.Y.Z" `
  --platform WINDOWS `
  --changelog "Описание изменений Windows"

# Загрузка Android APK (при необходимости)
python "C:\Users\Дима\.gemini\config\skills\projhub\scripts\projhub_cli.py" upload-release `
  --project-id proj-5d57635d `
  --file "android\AntigravityProxy-android.apk" `
  --version "vX.Y.Z" `
  --platform ANDROID `
  --changelog "Описание изменений Android"
```

---

## 9. Что делать, если что-то не работает (Troubleshooting)

| Проблема | Причина и что делать |
|---|---|
| **Статус «Не установлен Xray-core»** | Нажмите **«Скачать Xray»** на главной или во вкладке «Сервисы». Если GitHub недоступен напрямую — сначала сохраните рабочий HTTP-прокси в «Настройках», программа скачает `xray.exe` через него. Либо положите `xray.exe` вручную в `%LocalAppData%\XrayNL\`. |
| **Не включается «VPN на всё (TUN)»** | 1) Нужны права администратора (клиент сам запросит UAC при включении).<br>2) В `%LocalAppData%\XrayNL\` должен лежать **`wintun.dll`** рядом с `xray.exe`. |
| **Ошибка `400 User location is not supported` в Antigravity** | Прокси-сервер работает, но его выходной IP распознан Google как неподдерживаемый (частая проблема VPS/Cloudflare). Переключитесь на резидентный или чистый зарубежный прокси в «Настройках» и перезапустите Antigravity. |
| **Не проходит вход в Google (OAuth) в браузере** | Убедитесь, что во вкладке «Настройки» включено **«Проксировать вход в Google в браузере (PAC для Auth)»** или включите на время входа **«Системный прокси»**. Проверьте во вкладке «Сервисы», не стоит ли сторонний `AutoConfigURL`. |
| **Antigravity ходит мимо прокси / конфликт с AGUnlocker** | Откройте вкладку **«Сервисы»** и нажмите **«Остановить»** напротив предупреждения `ag_dns (AGUnlocker)` и **«Очистить Env»**, если обнаружены глобальные `HTTP_PROXY`/`HTTPS_PROXY`. Также проверьте, применён ли патч `language_server.exe`. Запустите `tools\diag.ps1` для проверки подключений к `:10809`. |
| **После запуска Antigravity через прокси не подключается Obsidian Prism (или другие CDP-инструменты)** | В версиях `v1.6.0+` клиент автоматически передаёт аргументы ярлыка и `--remote-debugging-port=0` при обнаружении Obsidian Prism. Убедитесь, что вы запускаете **обновлённый** `AntigravityProxy.exe` (v1.6.0+), нажмите «Запустить Antigravity» в клиенте, чтобы перезапустить процесс IDE с флагом отладки. |
| **Проблемы со звонками в Telegram или браузером по HTTP-прокси** | Для Telegram используйте встроенную кнопку **Telegram (SOCKS5)** (порт `10808`, поддержка UDP). Для браузера при HTTP-апстриме используйте режим TUN (блокирует QUIC UDP/443 автоматически) или `tools\block-quic.ps1`. |
| **На Android при включении VPN пишет «Выберите хотя бы одно приложение»** | Если хотите туннелировать весь телефон — переключите режим на **«VPN на всё»** на главном экране; для точечного режима выберите хотя бы одно приложение во вкладке «Приложения». |
| **На Android не работают сайты при HTTP-прокси** | Убедитесь, что внешний HTTP-прокси поддерживает метод `CONNECT` на порт `443` и DNS-запросы (`1.1.1.1:443` / `8.8.8.8:443`), так как `LocalHttpToSocksBridge` резолвит DNS через DoH поверх `HTTP CONNECT`. |
| **Где искать логи для диагностики?** | Windows: кнопка **«Настройки» → «Отладка»** (готовый отчёт со скрытыми паролями), файл `%TEMP%\antigravity-proxy.log`, либо `tools\enable-log.ps1` + `%LocalAppData%\XrayNL\access.log`. |
