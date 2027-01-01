# Changelog

## v1.0.2 — Windows Media Player Style & Smooth Transitions

### English
- **Windows 11 Media Player UI & Playback Fixes:**
  - Redesigned `PlayerView` with a sleek rounded bottom transport dock, circular accent Play/Pause button, centered transport controls, and clean Fluent flyouts for Audio/Subtitles and Playback Effects (speed, pure PCM audio boost, aspect ratio).
  - Made the embedded `libmpv` child `HWND` input-transparent (`WS_DISABLED` + `HTTRANSPARENT`), restoring reliable single-click play/pause, double-click fullscreen, mouse wheel volume, drag-and-drop subtitles, and unbroken keyboard shortcuts without focus theft.
  - Moved `libmpv` state polling off the UI thread (`Task.Run`) and added seek-bar cooldown so timeline scrubbing never snaps back on network streams.
- **Smooth Window & Page Transitions:**
  - Added smooth `200ms` crossfade + vertical slide transitions (`TransitioningContentControl`) when navigating between views, smooth poster fade-in animations, and a full-bleed TMDB backdrop hero card on movie/series detail pages.

### Українська
- **Плеєр у стилі Windows Media Player та виправлення багів:**
  - Повністю оновлено плеєр: закруглена панель керування внизу, велика кнопка Play/Pause, спливаючі меню аудіодоріжок/субтитрів та ефектів (швидкість, підсилення звуку, масштаб).
  - Виправлено перехоплення фокусу та миші вікном `libmpv` (`WS_DISABLED` + `HTTRANSPARENT`): подвійний клік на повний екран, пауза по кліку, гучність колесом миші та гарячі клавіші тепер працюють стабільно.
  - Прибрано затримки UI при опитуванні `libmpv` та виправлено повернення повзунка перемотки.
- **Плавні переходи вікон та сторінок:**
  - Додано плавну анімацію перемикання сторінок (`CrossFade` + легкий зсув), плавну появу постерів та кінематографічний фон на сторінках фільмів і серіалів.

### Русский
- **Плеер в стиле Windows 11 Media Player и исправление багов:**
  - Полностью переработан интерфейс плеера: компактный скруглённый нижний док с круглой кнопкой Play/Pause, всплывающие меню дорожек/субтитров и эффектов (скорость, усиление звука, формат кадра).
  - Исправлен перехват фокуса и мыши дочерним окном `libmpv` (`WS_DISABLED` + `HTTRANSPARENT`): клик паузы, двойной клик для полного экрана, колесо мыши для громкости и горячие клавиши теперь работают без сбоев.
  - Опрос состояния `libmpv` вынесен из UI-потока, добавлен cooldown перемотки, чтобы ползунок не откатывался при буферизации.
- **Плавность переключений окон и карточек:**
  - Добавлена плавная анимация переходов между разделами (`TransitioningContentControl` с `CrossFade`), плавное проявление постеров и кинематографичная шапка с бэкдропом на странице фильма или сериала.

## v1.0.1 — UI Overhaul, Player Controls & Window Chrome Fixes

### English
- **Player Controls & Native Window Chrome Fixed:**
  - Resolved Win32 `libmpv` child `HWND` airspace overlap so top and bottom playback control bars are always visible, crisp, and clickable.
  - Kept the Windows caption buttons (`Minimize`, `Maximize`, `Close`) in the top-right corner strictly unobstructed in windowed mode during playback.
  - Added full Win32 video surface interaction (click to focus, double-click to toggle fullscreen, mouse wheel volume control, pure black background erase, and automatic control bar auto-hide in fullscreen).
- **Redesigned Windows 11 Settings:**
  - Structured two-column Windows 11 setting rows with clear titles, descriptions, localized dropdown labels, Downloads folder picker, Torrent parser live connection test, and poster cache cleaner.
- **Home, Catalog & Performance Polish:**
  - Unified compact 46px titlebar layout eliminating redundant top spacing; added cinematic Hero banner with poster preview and slide switcher; added carousel `‹`/`›` arrow controls and bottom clearance so scrollbars never overlap card text.
  - Parallelized card metadata fetching in `DetailView` and fixed listener cleanup across all views.

### Українська
- **Виправлено плеєр та системні кнопки вікна:**
  - Усунено перекриття елементів керування поверхнею `libmpv` (Win32 `HWND` airspace) — верхня і нижня панелі керування тепер завжди видимі та чуйні.
  - Кнопки вікна у правому верхньому куті (Згорнути, Розгорнути, Закрити) більше не зникають під час перегляду у віконному режимі.
  - Додано керування прямо по відео (подвійний клік — повний екран, колесо миші — гучність, автоприховування панелей у повноекранному режимі).
- **Оновлений інтерфейс налаштувань і каталогу:**
  - Налаштування оформлено у стилі Windows 11 із двоколонковими рядками, зрозумілими підписами, вибором папки завантажень, тестом парсера торентів та очищенням кешу.
  - Прибрано зайві відступи у верхній панелі, додано оновлений Hero-банер, стрілки прокрутки каруселей та оптимізовано швидкість завантаження карток.

### Русский
- **Исправлены плеер и кнопки управления окном:**
  - Устранено перекрытие интерфейса видеоповерхностью `libmpv` (Win32 `HWND` airspace) — верхняя и нижняя панели управления плеером теперь всегда видны и корректно работают.
  - Системные кнопки окна в правом верхнем углу (Свернуть, Развернуть, Закрыть) больше не пропадают при включении фильма.
  - Добавлена прямая работа с видео-областью (двойной клик — полный экран, колесо мыши — громкость, плавное автоскрытие панелей в полноэкранном режиме).
- **Переработанный дизайн настроек и интерфейса:**
  - Настройки полностью переделаны в аккуратном стиле Windows 11: двухколоночные строки с описаниями, локализованные списки без технических имён, выбор папки загрузок, проверка парсера торрентов и очистка кэша.
  - Унифицирован верхний заголовок окна, переработан Hero-баннер, добавлены кнопки прокрутки каруселей и отступы от полос прокрутки, ускорена загрузка карточек и очищены подписки на события.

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
