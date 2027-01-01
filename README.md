# Prism Desktop

**Prism Desktop** — нативное кроссплатформенное приложение для **Windows 10/11** и **Linux** (`C#` / `.NET 8` / `Avalonia UI` / `FluentAvalonia`), созданное для удобного просмотра фильмов, сериалов, аниме и работы с торрентами на ПК.

> Мобильная версия для Android (с функцией отправки видео с телефона на ПК по Wi-Fi): [sh1zuku-svg/prism](https://github.com/sh1zuku-svg/prism).

---

## Как выглядит приложение

![Prism Desktop на Linux](docs/screenshots/linux-showcase.png)

### Главная страница и рекомендации
![Главная страница Prism Desktop](docs/screenshots/home.png)

### Карточка фильма, рейтинги и торренты
![Карточка фильма Prism Desktop](docs/screenshots/detail.png)

### Встроенный плеер `libmpv`
![Плеер Prism Desktop](docs/screenshots/player.png)

### Настройки оформления, TorrServer и системы
![Настройки Prism Desktop](docs/screenshots/settings.png)

---

## Основные возможности

- **Нативный дизайн под Windows 10/11 и Linux:**
  - **Windows 11 / Windows 10:** поддержка эффектов **Mica**, **Acrylic Blur**, скруглённых углов DWM и системного цвета акцента.
  - **Linux (X11 / Wayland / SteamOS):** аппаратный OpenGL-интерфейс, тёмная и светлая темы, сборка в `.deb`, `.AppImage` и `.tar.gz`.
  - **Prism Cinema:** фирменная тёмная кинотема.
- **Продвинутый встроенный плеер (`libmpv`):**
  - На **Windows:** рендер **D3D11 / DXVA2** (`4K HDR`, `HEVC`, `AV1`) с прозрачным DWM-оверлеем.
  - На **Linux:** прямой OpenGL-рендеринг через `mpv_render_context` (работает поверх **Wayland**, **X11** и в полноэкранном режиме без артефактов наложения окон).
  - **Чистое усиление звука** (`0..+12 dB`) без искажений (`FFmpeg volume + alimiter`), настройка задержки аудио и субтитров (`±0.5с`).
  - **Онлайн-поиск субтитров по TMDB** прямо из меню субтитров, настройка размера текста и перетаскивание `.srt` / `.ass` / `.vtt`.
  - **Настройка картинки** (яркость, контраст, насыщенность, гамма), **мини-плеер поверх окон (PiP)**, **скриншоты кадра** и **таймкод при наведении на полосу перемотки**.
  - Быстрый запуск во внешнем плеере (`PotPlayer`, `VLC`, `MPC-HC`, `mpv`, `Celluloid`, `Haruna`, `SMPlayer`).
- **Связка «Телефон ↔ ПК» (LAN Cast) и TorrServer:**
  - Автоматическая установка и запуск локального `TorrServer` одной кнопкой (или подключение к внешнему серверу).
  - Приём видео по локальной сети с **Prism Android** (UDP-автопоиск + HTTP-приёмник на порту `8195`).
  - Менеджер офлайн-загрузок с очередью, скоростью/ETA и фоновой работой в трее.
  - Поиск по **Jackett / JacRed / Prowlarr / TorrServer**, синхронизация закладок CUB и привязка `magnet:`-ссылок и `.torrent`-файлов.
- **Дополнительно на Windows:**
  - **JS-плагины Lampa** (через **Microsoft Edge WebView2**), медиа-клавиши **Windows SMTC** и **Discord Rich Presence**.

---

## Горячие клавиши плеера и приложения

| Клавиша | Действие |
|---|---|
| `Space` / `K` / Клик | Пауза / Воспроизведение |
| `←` / `→` | Перемотка назад / вперёд |
| `↑` / `↓` или колесо мыши | Громкость ±5% |
| `F` / `F11` / Двойной клик | Чистый полноэкранный режим |
| `I` | Мини-плеер поверх всех окон (PiP) |
| `S` | Сохранить скриншот кадра (`Изображения/Prism`) |
| `M` | Выключить / включить звук |
| `[` / `]` | Скорость воспроизведения (−0.25x / +0.25x) |
| `N` / `P` | Следующая / предыдущая серия |
| `H` | Скрыть / показать панель плеера |
| `F1` | Справка по горячим клавишам |
| `Ctrl + F` | Быстрый фокус в строку поиска |
| `Esc` | Выход из режима / закрытие плеера |

---

## Установка и запуск

### Windows 10 / 11
Скачайте со страницы [Releases](https://github.com/sh1zuku-svg/prism-desktop/releases):
- `prism-desktop-setup-v*.exe` — установщик Windows
- `prism-desktop-portable-v*-win-x64.zip` — портативная версия (не требует установки)

### Linux (Ubuntu / Debian / Arch / Fedora / SteamOS)
Скачайте со страницы [Releases](https://github.com/sh1zuku-svg/prism-desktop/releases):
- **Debian / Ubuntu (`.deb`):**
  ```bash
  sudo apt update
  sudo apt install ./prism-desktop_*_amd64.deb
  ```
- **Любой дистрибутив (`.AppImage`):**
  ```bash
  chmod +x PrismDesktop-*-x86_64.AppImage
  ./PrismDesktop-*-x86_64.AppImage
  ```
  > Для работы встроенного плеера в AppImage или архиве `.tar.gz` убедитесь, что в системе установлен `libmpv` (`sudo apt install libmpv2` на Ubuntu/Debian, `sudo pacman -S mpv` на Arch, `sudo dnf install mpv-libs` на Fedora). При установке через `.deb` зависимость `libmpv2 | libmpv1` подтягивается автоматически.

---

## Сборка из исходников (.NET 8 SDK)

```bash
git clone https://github.com/sh1zuku-svg/prism-desktop.git
cd prism-desktop
dotnet test

# Windows x64:
dotnet publish src/Prism.Desktop/Prism.Desktop.csproj -c Release -f net8.0-windows10.0.19041.0 -r win-x64 --self-contained true -o publish/win-x64

# Linux x64:
dotnet publish src/Prism.Desktop/Prism.Desktop.csproj -c Release -f net8.0 -r linux-x64 --self-contained true -o publish/linux-x64
```

---

## Лицензия

Проект распространяется под лицензией [MIT](LICENSE).
