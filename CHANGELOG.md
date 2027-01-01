# Changelog

## v1.0.0 — Initial Windows Desktop Release

### English
- **Native Windows 10 & Windows 11 Desktop App** built with C# (.NET 8), Avalonia UI, and FluentAvalonia — completely independent from mobile Android builds while sharing the Lampa/TMDB/CUB/TorrServer ecosystem.
- **Adaptive Windows Visual Styles:**
  - **Auto / Windows 11:** Native Mica backdrop, DWM rounded window corners, and Windows system accent sync.
  - **Windows 10:** Acrylic Blur glass backdrop and crisp classic Fluent geometry.
  - **Prism Cinema:** Dedicated dark cinema theme with warm prism accents.
- **Embedded `libmpv` Hardware Player:**
  - Direct3D 11 / DXVA2 hardware video decoding (`4K HDR`, `HEVC`, `AV1`, `Dolby Vision`).
  - Clean FFmpeg linear audio gain boost (`alimiter` dynamics protection without muffled compression).
  - Full audio & subtitle track selector, drag-and-drop `.srt`/`.ass`/`.vtt` subtitles, skip intro/outro buttons, and external player launch (`PotPlayer`, `VLC`, `MPC-HC`).
  - Keyboard & mouse wheel shortcuts (`Space`, arrows, `F`, `M`, `[`/`]`, scroll volume/seek).
- **Embedded `TorrServer` & Desktop Download Manager:**
  - One-click automatic installation and background lifecycle management of `TorrServer-windows-amd64.exe` (or connect your own remote server).
  - Dedicated Download Manager with per-file selection, concurrent download queue, live speed/ETA progress, system tray icon, and background downloads when minimized to tray.
  - Jackett, Torznab, Prowlarr, and RuTor/JacRed search with smart quality/HDR/audio/voiceover badges and one-click quality/torrent presets.
- **Desktop OS Integrations:**
  - Windows Media Transport Controls (SMTC — lockscreen/media keys support).
  - Discord Rich Presence for movies, episodes, and catalog browsing.
  - Lampa JS Plugins runtime via Microsoft Edge WebView2 (`Lampa.Plugin`, `Lampa.Manifest`, `Lampa.Listener`, modals, and online sources).
  - Automatic GitHub Releases update checker with changelog dialog and installer launcher.

### Українська
- **Нативний десктопний застосунок для Windows 10 та Windows 11** на базі C# (.NET 8), Avalonia UI та FluentAvalonia з повною підтримкою екосистеми Lampa, TMDB, CUB та TorrServer.
- **Адаптивні стилі оформлення Windows:**
  - **Авто / Windows 11:** системний ефект Mica, закруглені кути DWM та синхронізація системного акценту Windows.
  - **Windows 10:** ефект Acrylic Blur та класична строга геометрія Fluent.
  - **Prism Cinema:** темна кінотема з акцентами у стилі Prism.
- **Вбудований апаратний плеєр `libmpv`:**
  - Апаратне декодування D3D11 / DXVA2 (`4K HDR`, `HEVC`, `AV1`, `Dolby Vision`).
  - Чисте підсилення гучності через FFmpeg (`volume` + `alimiter` без спотворень і глухого звуку).
  - Вибір аудіодоріжок та субтитрів, перетягування `.srt`/`.ass`/`.vtt` файлів, гарячі клавіші та керування колесом миші, запуск у `PotPlayer` / `VLC` / `MPC-HC`.
- **Вбудований `TorrServer` та менеджер завантажень:**
  - Автоматичне завантаження та запуск `TorrServer-windows-amd64.exe` або підключення віддаленого сервера.
  - Менеджер завантажень з вибором файлів торента, індикацією швидкості/ETA, іконкою в системному треї та фоновим завантаженням при згортанні.
  - Пошук через Jackett, Torznab, Prowlarr, RuTor/JacRed із готовими пресетами індексаторів.
- **Інтеграція з Windows та екосистемою:**
  - Windows SMTC (керування медіаклавішами та на екрані блокування), Discord Rich Presence, JS-плагіни Lampa на базі WebView2 та автооновлення з GitHub Releases.

### Русский
- **Нативное десктопное приложение для Windows 10 и Windows 11** на базе C# (.NET 8), Avalonia UI и FluentAvalonia с полной поддержкой экосистемы Lampa, TMDB, CUB и TorrServer.
- **Адаптивные стили оформления Windows:**
  - **Авто / Windows 11:** системный материал Mica, скруглённые углы DWM и синхронизация системного акцента Windows.
  - **Windows 10:** эффект Acrylic Blur и классическая чёткая геометрия Fluent.
  - **Prism Cinema:** фирменная тёмная кинотема с тёплыми акцентами Prism.
- **Встроенный аппаратный плеер `libmpv`:**
  - Аппаратное декодирование D3D11 / DXVA2 (`4K HDR`, `HEVC`, `AV1`, `Dolby Vision`).
  - Чистое усиление громкости через линейный фильтр FFmpeg (`volume` + `alimiter` без искажений и «звука как из банки»).
  - Выбор аудиодорожек и субтитров, drag-and-drop для `.srt`/`.ass`/`.vtt`, горячие клавиши и управление колесом мыши, а также запуск во внешнем плеере (`PotPlayer`, `VLC`, `MPC-HC`).
- **Встроенный `TorrServer` и менеджер загрузок:**
  - Автоматическая установка и запуск локального `TorrServer-windows-amd64.exe` в фоне или подключение внешнего сервера.
  - Менеджер загрузок с выбором конкретных файлов торрента, очередью, прогрессом скорости и ETA, иконкой в системном трее и фоновой загрузкой.
  - Поиск через Jackett, Torznab, Prowlarr, RuTor/JacRed с готовыми пресетами популярных индексаторов и разбором тегов качества/озвучки.
- **Интеграция с Windows и плагинами:**
  - Поддержка системных клавиш медиа (Windows SMTC), Discord Rich Presence, запуск JS-плагинов Lampa через WebView2 и автопроверка обновлений из GitHub Releases.
