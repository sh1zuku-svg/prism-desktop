# Changelog

## v1.5.0 — Cinema UI Redesign, Mood Picker, Release Timetable, Person Cards & Web Remote (Windows & Linux)

### English
- **Cinema UI Redesign:**
  - Seamless edge-to-edge Hero banners on Home and Title Details with smooth gradient scrims blending directly into the `#0B0C10` dark canvas, crisp drop-shadowed posters, and unified SVG `PathIcon` controls.
  - Wide `16:9` Continue Watching cards with live progress bars on Home, `16:9` TV episode still cards (`StillPath`) with watched checkmarks and playback progress, and hidden horizontal carousel scrollbars while keeping smooth arrow/wheel navigation.
  - Redesigned Torrent list cards with semantic quality/HDR/Dolby Vision/voiceover pill badges, color-coded seeder status dots, preferred-voice highlighting, and vector action buttons.
  - Unified **Library** navigation hub (`LibraryHubView`) with instant in-place switching between **Bookmarks**, **History**, and **Release Timetable**.
- **Mood Picker ("What to Watch?"):**
  - Integrated directly into the Home Hero action row with genre, era, minimum rating, and movie/series filters plus an instant randomizer.
- **Release Timetable, Person Detail & Bookmarks:**
  - New **Release Timetable** calendar for upcoming TV episodes (`Today`, `Tomorrow`, `This Week`, `Next Week`).
  - Interactive **Actor & Director Detail** pages (`PersonDetailView`) with biography and filmography carousels.
  - Expanded 7-category **Bookmark Picker** (`Favorite`, `Watch later`, `Watching`, `Watched`, `Dropped`, `Scheduled`, `History`).
- **Browser Web Remote & Smart Resume:**
  - Built-in mobile-friendly **Web Remote UI** served at `http://<lan-ip>:8195/` for controlling playback from any browser on the local network.
  - Interactive **Ask where to resume** HUD prompt alongside `Auto` and `Start from beginning` playback modes.

### Українська
- **Оновлений кіно-інтерфейс:**
  - Повноширинний безрамковий Hero на Головній та в картці тайтла з плавним розчиненням у темний фон `#0B0C10`, векторними SVG-іконками `PathIcon` і прихованими скроллбарами каруселей.
  - Широкі `16:9` картки «Продовжити перегляд» із прогрес-баром на Головній, `16:9` картки серій із кадрами (`StillPath`) та відмітками перегляду, а також нові картки торентів із кольоровими бейджами якості, HDR, озвучок та статусу сідів.
  - Єдиний розділ **Бібліотека** (`LibraryHubView`) зі швидким перемиканням між **Закладками**, **Історією** та **Календарем виходів**.
- **«Що подивитися?» (Mood Picker), Календар і Сторінки персон:**
  - Підбір фільму чи серіалу за настроєм прямо з головного екрана, розклад виходу серій, картки акторів/режисерів із біографією та фільмографією, а також 7 категорій закладок.
- **Веб-пульт у браузері та розумне продовження:**
  - Вбудований веб-пульт на `http://<lan-ip>:8195/` для керування плеєром з будь-якого смартфона в локальній мережі та вибір позиції продовження (`ResumeMode.Ask`).

### Русский
- **Обновлённый кино-интерфейс:**
  - Полноширинный безрамочный Hero на Главной и странице тайтла с плавным переходом в фон `#0B0C10`, векторными SVG-иконками `PathIcon` и скрытыми полосами прокрутки каруселей.
  - Широкие `16:9` карточки «Продолжить просмотр» с прогресс-баром на Главной, `16:9` карточки серий с кадрами (`StillPath`) и отметкой просмотра, а также обновлённые карточки торрентов с цветными пилюлями качества, HDR, озвучек и индикатором сидов.
  - Единый раздел **Библиотека** (`LibraryHubView`) с быстрым переключением между **Закладками**, **Историей** и **Календарём выходов**.
- **«Что посмотреть?» (Mood Picker), Календарь и Персоны:**
  - Подбор случайного фильма/сериала по жанру, эпохе и рейтингу прямо из Hero-ряда, расписание ближайших серий, страницы актёров и режиссёров с фильмографией и расширенный выбор из 7 категорий закладок.
- **Веб-пульт в браузере и выбор позиции продолжения:**
  - Мобильный веб-пульт на `http://<lan-ip>:8195/` для управления плеером с телефона без доп. приложений и интерактивный выбор в HUD (`ResumeMode.Ask`).

## v1.4.0 — LAN Remote Control & Sync, Smart Player, Trackers & Watch Stats (Windows & Linux)

### English
- **LAN Remote Control & Wi-Fi Sync (Mobile ↔ PC):**
  - Built-in LAN server endpoints (`GET /status`, `POST /remote`, `GET /sync/export`, `POST /sync/import`) enabling live playback control, seek, volume, episode switching, fullscreen/stop, and cross-platform bookmark/timeline/settings sync from Prism Android.
- **Player Enhancements (Windows & Linux):**
  - **Sleep Timer** (`15m`, `30m`, `45m`, `60m`, or **End of Episode**) with live HUD badge and auto-pause.
  - **Night Mode Audio (DRC):** Real-time `dynaudnorm` filter toggle inside Player Speed & Audio modal and Player settings.
  - **AniSkip:** Automatic MAL ID lookup & opening/ending (`OP`/`ED`) interval skip chip + optional Auto-skip OP/ED setting.
- **Smart Downloads & Cleanup:**
  - Automatically pre-download the next episode once ≥35% of the current episode is watched, plus **Delete watched** cleanup (`≥90%`) in Downloads Manager.
- **Torrents & Multi-Server:**
  - Hide **CAMRip / TS / TC / Screener** toggle, audio language filter (`RU`, `UK`, `EN`, `JA`), customizable default torrent sort, preferred voiceover highlighting (`★`) & prioritization, and **TorrServer Profiles** switcher in Settings.
- **Trackers & Watch Statistics:**
  - **Trakt.tv** OAuth Device Code sign-in, Watchlist import to Bookmarks, and automatic `start`/`pause`/`stop` scrobbling (BYO Client ID/Secret).
  - **Shikimori** anime rating badges on animation cards & auto-marking watched episodes (`≥88%`).
  - **Watch Statistics** summary card (total watch time, completed movies & episodes, active progress, bookmarks) in the Account tab.

### Українська
- **Віддалене керування по LAN та Wi-Fi синхронізація (Смартфон ↔ ПК):**
  - Ендпоїнти `GET /status`, `POST /remote`, `GET /sync/export`, `POST /sync/import` для керування відтворенням і двосторонньої синхронізації з Prism Android.
- **Покращення плеєра (Windows і Linux):**
  - **Таймер сну** (`15`/`30`/`45`/`60` хв або **Наприкінці серії**) з індикатором у HUD та автопаузою.
  - **Нічний режим звуку (DRC):** фільтр вирівнювання діалогів `dynaudnorm` у плеєрі й налаштуваннях.
  - **AniSkip:** автоматичне визначення опенінгів/ендингів (`OP`/`ED`) із динамічною кнопкою пропуску та опцією автопропуску.
- **Розумні завантаження:** автозавантаження наступної серії (після `≥35%` перегляду) та кнопка **«Видалити переглянуті»** (`≥90%`).
- **Торенти та профілі TorrServer:** фільтр екранoк (**CAMRip**), фільтр мов, сортування за замовчуванням, пріоритетні озвучки (`★`) і перемикання профілів TorrServer.
- **Trakt.tv, Shikimori та Статистика переглядів:** OAuth-вхід Trakt, імпорт Watchlist, авто-скробблінг, оцінки Shikimori на картках аніме та статистика переглядів у вкладці акаунта.

### Русский
- **Удалённое управление по LAN и Wi-Fi синхронизация (Смартфон ↔ ПК):**
  - Серверные маршруты `GET /status`, `POST /remote`, `GET /sync/export`, `POST /sync/import` для управления плеером с телефона и двусторонней синхронизации с Prism Android.
- **Улучшения плеера (Windows и Linux):**
  - **Таймер сна** (`15`, `30`, `45`, `60` мин или **В конце серии**) с бейджем в HUD и автопаузой.
  - **Ночной режим звука (DRC):** динамическая нормализация `dynaudnorm` для тихих диалогов в меню скорости/звука и настройках.
  - **AniSkip:** определение таймкодов опенингов и эндингов (`OP`/`ED`) с кнопкой быстрого пропуска и опциональным автопропуском.
- **Умные загрузки и очистка:** автоскачивание следующей серии после `≥35%` просмотра и кнопка **«Удалить просмотренные»** (`≥90%`) в Загрузках.
- **Торренты и профили TorrServer:** фильтр экранок (**CAMRip / TS / TC / Screener**), фильтр языков озвучки, настраиваемая сортировка по умолчанию, приоритетные озвучки (`★`) и менеджер профилей **TorrServer** в Настройках.
- **Trakt.tv, Shikimori и Статистика просмотров:** OAuth Device Code вход в Trakt, импорт Watchlist в Закладки, авто-скробблинг, рейтинг Shikimori на карточках аниме и сводка статистики в разделе аккаунта.

## v1.3.1 — Desktop Movie Card Redesign, Smooth Animations & Discord Rich Presence Fix

### English
- **Desktop Movie / Series Card Redesign:**
  - Top-aligned poster right beside the title with a compact 360px atmospheric backdrop header and smooth scrims.
  - Added rich rating & metadata pills (`TMDB` with votes, `IMDb`, `KP`, year, age rating, runtime, release status, seasons/episodes, genre chips), an **About this title** info card (director/creators, country, release date, studio, budget, box office, original title), horizontal **Cast** portraits strip (click to search), and **Collection** carousel.
- **Smoother UI Animations:**
  - Added `CubicEaseOut` transitions across cards, buttons, image fade-in, player HUD, eased horizontal carousel scrolling (`‹` / `›`), and clean `CrossFade` page navigation.
- **Cross-Platform Discord Rich Presence Fix (Windows & Linux):**
  - Replaced placeholder client ID and legacy library with a native Discord IPC client supporting Windows Named Pipes and Linux Unix Domain Sockets (native, Flatpak, Snap) plus `Watching` activity type (`type: 3`), user-configurable `Discord Application ID` in Settings, clean movie/series title (never raw torrent names), TMDB poster cover, ratings & age rating, live duration progress bar, and TMDB link button.

### Українська
- **Оновлена картка фільму / серіалу для ПК:**
  - Постер вирівняний по верхньому краю поруч із назвою, компактний фоновий банер 360px із плавним градієнтом.
  - Додано бейджи `TMDB`, `IMDb`, `КП`, віковий рейтинг, тривалість, статус, жанри, блок **«Докладніше про тайтл»** (режисер, країна, дата виходу, студія, бюджет, збори), стрічку **акторів** і карусель **колекції**.
- **Плавніші анімації інтерфейсу** (`CubicEaseOut`, плавний скрол каруселей, проявлення обкладинок і `CrossFade` переходів).
- **Виправлено Discord Rich Presence (Windows і Linux):** нативний IPC-клієнт (включно з Flatpak/Snap), налаштовуваний `Discord Application ID` у налаштуваннях, статус `Watching`, чиста назва фільму, постер TMDB, оцінки, рейтинг, живий таймер тривалості та кнопка TMDB.

### Русский
- **Переработанная карточка фильма / сериала для ПК:**
  - Обложка закреплена вверху рядом с заголовком, а фоновый баннер стал компактнее (360px с плавным градиентом) вместо растяжения на весь экран.
  - Добавлены бейджи рейтингов (`TMDB` с голосами, `IMDb`, `КП`), возрастной рейтинг, длительность, статус, чипы жанров, блок **«Подробнее о тайтле»** (режиссёр/создатели, страна, дата выхода, студия, бюджет, сборы, оригинал), лента **актёров** (клик запускает поиск) и карусель **коллекции**.
- **Более плавные и приятные анимации:** `CubicEaseOut` для карточек, кнопок, подгрузки обложек и HUD плеера, плавная прокрутка каруселей и `CrossFade` при смене страниц.
- **Исправленный Discord Rich Presence (Windows и Linux):**
  - Реализован прямой Discord IPC (Named Pipes на Windows + Unix-сокеты на Linux, включая Flatpak и Snap), настраиваемый **Discord Application ID** в настройках, статус **`Смотрит` (`Watching`)**, чистое название фильма (не торрент-файл), обложка TMDB, оценки, возрастной рейтинг и живая полоса прогресса с длительностью.

## v1.3.0 — Full RU/UK/EN Multilingual UI & Playback Smoothness Fix

### English
- **Playback Smoothness & Stutter Fix (`libmpv` + HUD + TorrServer):**
  - Eliminated per-frame and per-tick `NativeLibrary.GetExport` + delegate marshaling overhead in `MpvNative` using cached unmanaged function pointers (`delegate* unmanaged[Cdecl]`) and allocation-free `mpv_get_property` double/flag reads.
  - Replaced coarse locking with `ReaderWriterLockSlim` so background telemetry reads never stall UI commands (`Pause`, `Seek`, `Volume`), and coalesced Linux OpenGL render requests (`MpvOpenGlHost`).
  - Upgraded `libmpv` streaming & cache tuning (`demuxer-max-bytes=256M`, `demuxer-max-back-bytes=64M`, `demuxer-readahead-secs=45`, `cache-secs=60`, `framedrop=vo`, and automatic HTTP stream reconnects).
  - Cached SVG `StreamGeometry` icons and skipped updating hidden HUD controls / background TorrServer JSON polling while video plays smoothly, eliminating transparent DWM/Skia overlay repaints.
- **Full Multilingual Support (`RU` / `UK` / `EN`) on Windows & Linux:**
  - Centralized [`L10n`](src/Prism.Core/I18n/L10n.cs) provider with live UI language switching across menus, catalog, details, torrents, downloads, tray, player HUD, modals, and settings.
- **Updated English `README.md`:** Clean overview, features, tech stack, and setup guide.

### Українська
- **Усунення фризів та підвисань під час перегляду (`libmpv` + HUD + TorrServer):**
  - Прибрано постійний виклик `NativeLibrary.GetExport` та алокації делегатів у `MpvNative` через кешовані нативні вказівники й пряме читання `mpv_get_property`.
  - Впроваджено `ReaderWriterLockSlim` і коалесценцію кадрів `MpvOpenGlHost`, щоб опитування стану не блокували керування плеєром.
  - Посилено буферизацію (`demuxer-max-bytes=256M`, `64M` назад, 45 с уперед, `framedrop=vo` і авто-перепідключення HTTP-потоку).
  - Вимкнено зайві перемальовування прихованого HUD поверх відео та фонові HTTP-запити до TorrServer під час стабільного відтворення.
- **Повна мультимовність (`RU` / `UK` / `EN`) для Windows та Linux:**
  - Миттєве перемикання мови всього інтерфейсу в налаштуваннях без перезапуску.
- **Оновлений англомовний `README.md`.**

### Русский
- **Исправление периодических пролагов при просмотре (`libmpv` + HUD + TorrServer):**
  - Убраны постоянные вызовы `NativeLibrary.GetExport` и аллокации делегатов в `MpvNative` — заменены на кешированные нативные указатели функций и прямое числовое чтение `mpv_get_property`.
  - Заменена блокировка на `ReaderWriterLockSlim` + добавлена коалесценция кадров в `MpvOpenGlHost` на Linux.
  - Увеличена буферизация потока (`demuxer-max-bytes=256M`, `64M` назад, `45с` вперёд, `cache-secs=60`, `framedrop=vo` и автопереподключение `stream-lavf-o`).
  - Кешированы SVG-иконки HUD, отключены лишние перерисовки скрытого прозрачного HUD поверх видео (DWM на Windows и Skia на Linux) и фоновые опросы TorrServer во время воспроизведения.
- **Полная мультиязычность (`RU` / `UK` / `EN`) на Windows и Linux:**
  - Живое переключение языка всего интерфейса, трея, каталога, плеера и настроек без перезапуска.
- **Обновлённый `README.md` на английском языке.**

## v1.2.0 — First Linux Release (.deb / .AppImage / .tar.gz), OpenGL Player & Video Tuning

### English
- **Official Linux x64 Support (`.deb`, `.AppImage`, `.tar.gz`):**
  - Multi-targeted `Prism.Desktop` across Windows (`net8.0-windows10.0.19041.0`) and Linux (`net8.0`), cleanly excluding Windows-only WebView2 plugins on Linux while keeping full TMDB/CUB catalog, Torrents, TorrServer auto-install (`chmod +x`), Downloads Manager, External Players (`mpv`, `vlc`, `celluloid`, `haruna`, `smplayer`), LAN Cast, and `.desktop`/`xdg-mime` `magnet:` support.
  - Built a native **`mpv_render_context` OpenGL (`OpenGlControlBase`)** player host and unified in-grid HUD overlay (`PlayerHudContent`) so playback and controls work smoothly across **Wayland**, **X11**, and **SteamOS**, including true borderless fullscreen.
  - Auto-updater on Linux now automatically recognizes `.AppImage`, `.deb`, and `.tar.gz` release assets.
- **New Cross-Platform Player & UI Features (Windows + Linux):**
  - **Video Picture Equalizer:** Adjust Brightness, Contrast, Saturation, and Gamma live in `libmpv` from the player HUD (with one-click reset).
  - **Keyboard Shortcuts Cheat Sheet (`F1`):** Built-in overlay listing every player hotkey.
  - **Customizable Intro Skip Duration:** Choose `+30с / +60с / +85с / +90с / +120с` in Settings.
  - Updated `README.md` with real desktop screenshots and Linux install instructions.

### Українська
- **Перший офіційний реліз для Linux x64 (`.deb`, `.AppImage`, `.tar.gz`):**
  - Додано мультитаргет-збірку для **Linux (`net8.0`)** та Windows: на Linux працюють каталог TMDB/CUB, пошук і менеджер торентів, автовстановлення `TorrServer`, завантаження, зовнішні плеєри (`mpv`, `vlc`, `celluloid`, `haruna`), прийом з телефону (LAN Cast) і прив'язка `magnet:` через `.desktop` / `xdg-mime` (WebView2-плагіни тимчасово залишено лише для Windows).
  - Реалізовано апаратний **OpenGL-плеєр (`mpv_render_context` у `OpenGlControlBase`)** зі спільним HUD усередині вікна — стабільна робота на **Wayland**, **X11** та **SteamOS**.
- **Нові функції для Windows і Linux:**
  - **Налаштування зображення в плеєрі:** регулювання яскравості, контрасту, насиченості та гами в реальному часі + швидке скидання.
  - **Шпаргалка гарячих клавіш (`F1`)** прямо у плеєрі.
  - **Налаштування тривалості пропуску заставки** (`30–120 сек`) у налаштуваннях.
  - Оновлено `README.md` зі скріншотами інтерфейсу та інструкцією встановлення на Linux.

### Русский
- **Первый официальный релиз для Linux x64 (`.deb`, `.AppImage`, `.tar.gz`):**
  - Добавлена кроссплатформенная сборка под **Linux (`net8.0`)**: работают каталог TMDB/CUB, торренты, автоустановка и запуск локального `TorrServer`, менеджер загрузок, внешние плееры (`mpv`, `vlc`, `celluloid`, `haruna`, `smplayer`), приём видео с телефона (LAN Cast) и привязка `magnet:` / `.torrent` через `.desktop` и `xdg-mime` (JS-плагины WebView2 отключены на Linux).
  - Реализован встроенный **OpenGL-рендерер `libmpv` (`mpv_render_context`)** внутри Avalonia с единым оверлеем `PlayerHudContent` — плеер и полноэкранный режим работают одинаково стабильно на **Wayland**, **X11** и **SteamOS**.
  - Автообновление на Linux автоматически распознаёт `.AppImage`, `.deb` и `.tar.gz`.
- **Новые функции для Windows и Linux:**
  - **Настройка изображения в плеере:** ползунки яркости, контраста, насыщенности и гаммы в реальном времени (кнопка в верхней панели) + сброс.
  - **Окно горячих клавиш (`F1` или кнопка `?`)** прямо в плеере.
  - **Выбор времени пропуска заставки** (`30 / 60 / 85 / 90 / 120 сек`) в настройках.
  - Обновлён `README.md` — добавлены реальные скриншоты интерфейса и инструкции по установке на Linux.

## v1.1.0 — Mini-Player PiP, Online Subtitles, LAN Cast & Windows Magnet Integration

### English
- **Player Upgrades (`libmpv` + HUD):**
  - **Seekbar Hover Timecode Preview:** Hovering over the progress bar now shows a live timestamp tooltip.
  - **Mini-Player / Always-on-Top PiP (`I`):** Compact borderless 480×270 floating window pinned in the corner of the screen.
  - **Screenshot Capture (`S`):** One-click PNG frame capture saved to `Pictures\Prism`.
  - **Online Subtitle Search & Tuning:** Search and load `.srt`/`.vtt` subtitles by TMDB ID directly from the Subtitles drawer, plus subtitle size (`80%–150%`) and audio/subtitle sync delay (`±0.5s`).
- **Phone ↔ PC LAN Cast Receiver:**
  - Zero-config UDP discovery (`8196`) + HTTP receiver (`8195`) so **Prism Android** on the same Wi-Fi can discover your PC and cast streams directly into Prism Desktop.
- **Windows Integration & Continue Watching:**
  - Added per-user `magnet:` URI & `.torrent` file association in Settings (`HKCU\Software\Classes`) with startup argument handling.
  - Home screen "Продолжить просмотр" now prioritizes active unfinished timelines (1%–94%).

### Українська
- **Оновлення плеєра:**
  - **Попередній перегляд часу на таймлайні:** наведення на смугу перемотування показує точний таймкод.
  - **Міні-плеєр поверх усіх вікон (`I`):** компактне вікно 480×270 у кутку екрана.
  - **Скріншот кадра (`S`):** збереження PNG у `Зображення\Prism`.
  - **Онлайн-пошук субтитрів і синхронізація:** пошук субтитрів за TMDB ID, вибір розміру шрифту та корекція затримки аудіо/субтитрів.
- **Прийом відео з телефону (LAN Cast) та Windows-інтеграція:**
  - Автовиявлення ПК у Wi-Fi мережі для миттєвого запуску відео з **Prism Android**.
  - Прив'язка `magnet:`-посилань і `.torrent`-файлів до Prism Desktop у налаштуваннях.

### Русский
- **Новые возможности плеера:**
  - **Таймкод при наведении на полосу перемотки:** точная подсказка времени в точке курсора.
  - **Мини-плеер поверх окон (PiP, клавиша `I`):** компактное плавающее окно 480×270 в углу экрана.
  - **Скриншот кадра (клавиша `S`):** сохранение PNG-кадра в папку `Изображения\Prism`.
  - **Поиск субтитров онлайн и настройка синхронизации:** поиск и загрузка субтитров по TMDB прямо из плеера, выбор размера шрифта (`Мелкие` — `Огромные`) и коррекция задержки звука и субтитров (`±0.5с`).
- **Приём видео с телефона по Wi-Fi (LAN Cast):**
  - Встроенный приёмник (порт `8195` + автопоиск в локальной сети) для отправки фильмов напрямую с **Prism Android** на ПК.
- **Интеграция с Windows и «Продолжить просмотр»:**
  - Кнопка привязки `magnet:`-ссылок и `.torrent`-файлов к Prism в настройках + обработка аргументов запуска.
  - На главной странице блок «Продолжить просмотр» теперь в первую очередь поднимает недосмотренные фильмы и серии.

## v1.0.4 — Clean Vector Player UI & Pure Fullscreen

### English
- **Complete Player HUD Rework (Vector Icons, Zero Emoji):**
  - Replaced all emoji and Unicode text glyphs in the player overlay with crisp vector `PathIcon` controls, hover/press animations, and clean translucent edge gradients that keep the center of the picture unobstructed.
  - Added automatic mouse cursor hiding when the HUD fades out during playback.
- **Pure Fullscreen Mode:**
  - Fixed `MainWindow` root grid row sizing (`Auto,*`) and `AppWindow` `Maximized` → `FullScreen` transition so the app title bar, TorrServer status pill, and window caption buttons (`- □ ×`) completely disappear in fullscreen, leaving only the video on screen.

### Українська
- **Повна переробка інтерфейсу плеєра (векторні іконки без емодзі):**
  - Усі емодзі та текстові символи в плеєрі замінено на чіткі векторні `PathIcon`-кнопки з плавною анімацією наведення та чистим напівпрозорим градієнтом лише по краях екрана.
  - Додано автоматичне приховування курсора миші разом із панеллю керування.
- **Справжній повноекранний режим без зайвих елементів:**
  - Виправлено розмітку вікна та перехід із розгорнутого стану у повний екран: заголовок програми, індикатор TorrServer та системні кнопки вікна повністю приховуються, залишаючи на екрані лише фільм.

### Русский
- **Полная переработка кнопок и интерфейса плеера (векторные иконки без эмодзи):**
  - Все эмодзи и текстовые символы в плеере заменены на аккуратные векторные `PathIcon`-кнопки с плавной анимацией наведения и прозрачным градиентом только по краям, не затемняющим центр фильма.
  - Добавлено автоматическое скрытие курсора мыши при скрытии панели управления.
- **Чистый полноэкранный режим (на экране только фильм):**
  - Исправлена разметка главного окна и переход из развёрнутого состояния в полноэкранный режим: верхняя панель заголовка, плашка TorrServer и системные кнопки окна полностью скрываются — в фуллскрине остаётся только видео.

## v1.0.3 — Transparent Mobile-Style Player HUD, Fullscreen Fix & External Players

### English
- **Redesigned Transparent Player HUD (Mobile Prism Parity):**
  - Replaced opaque top/bottom player toolbars with a real transparent DWM overlay window (`PlayerHudWindow`) directly atop edge-to-edge hardware-accelerated `libmpv` video.
  - Features smooth fade-in/fade-out scrim gradients, large centered circular `▶ / ⏸` & `↺/↻` transport buttons, floating top track/subtitle/speed/boost/episode controls, bottom seekbar with `+85с` Skip Intro & Next Episode chips, next-episode countdown overlay, lock mode, and in-HUD translucent drawers.
- **True Borderless Fullscreen Fixed:**
  - Fixed `AppWindow` fullscreen transitions (`F`, `F11`, double-click, or `⛶`) so the player expands across 100% of the monitor without titlebar/taskbar borders remaining visible.
- **First-Class Windows External Players Support:**
  - Added automatic detection (`ExternalPlayerService`) for **PotPlayer**, **VLC Media Player**, **MPC-HC**, **MPC-BE**, **mpv**, **mpv.net**, and **KMPlayer**, plus custom `.exe` selection.
  - Added "Use External Player by Default" and installed-player picker in Settings, plus one-click external player launch from the Player HUD, Torrent file list, and Downloads Manager.

### Українська
- **Новий прозорий плеєр у стилі мобільної версії Prism:**
  - Замість суцільних чорних панелей реалізовано напівпрозорий оверлей (`PlayerHudWindow`) поверх відео на весь екран із плавним зникненням.
  - Великі центральні кнопки `↺ / ▶ / ↻`, верхня панель доріжок/субтитрів/серій/швидкості/підсилення, чипси `+85с` і «Наступна серія», таймер переходу та прозорі меню всередині плеєра.
- **Виправлено повноекранний режим (`F` / `F11` / подвійний клік / `⛶`):**
  - Вікно коректно переходить у справжній безрамковий повноекранний режим поверх панелі задач.
- **Підтримка зовнішніх плеєрів Windows:**
  - Автовизначення **PotPlayer**, **VLC**, **MPC-HC**, **MPC-BE**, **mpv**, **KMPlayer** + вибір `.exe` вручну, перемикач у налаштуваннях та швидкий запуск із плеєра, торентів і завантажень.

### Русский
- **Переработанный прозрачный плеер (как в мобильной версии Prism):**
  - Вместо непрозрачных верхних и нижних полос реализован настоящий полупрозрачный HUD-оверлей (`PlayerHudWindow`) поверх видеопотока от края до края с плавным появлением и автоскрытием.
  - Большие центральные кнопки `↺ / ▶ / ↻`, верхнее меню серий/дорожек/субтитров/скорости/усиления, быстрые кнопки `+85с` и «Следующая серия», блокировка экрана и полупрозрачные встроенные шторки списков.
- **Исправлен полноэкранный режим (`F` / `F11` / двойной клик / кнопка `⛶`):**
  - Исправлена работа полноэкранного режима на `AppWindow` — плеер теперь полноценно разворачивается на 100% экрана без рамок и заголовка.
- **Полноценная поддержка внешних плееров:**
  - Автопоиск установленных на ПК плееров (**PotPlayer**, **VLC**, **MPC-HC**, **MPC-BE**, **mpv**, **mpv.net**, **KMPlayer**) и ручной выбор `.exe`.
  - В настройках добавлен переключатель «Использовать внешний плеер по умолчанию» и выбор найденного плеера, а также быстрый запуск внешнего плеера прямо из оверлея плеера, списка файлов торрента и менеджера загрузок.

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
