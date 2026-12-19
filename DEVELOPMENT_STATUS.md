# DEVELOPMENT_STATUS — NEXUS Desktop 0.2.0 Reborn

Статус: **этап собран и проверен в GitHub Actions** (run 50489767844,
коммит 1189978): restore → build (0 ошибок) → тесты xunit (все зелёные) →
publish win-x64 single-file → Nexus-Portable.zip → Inno Setup →
SHA256SUMS.txt → артефакты → пре-релиз `v0.2.0-alpha.12.1`
(релиз 0.1.0 не тронут). В песочнице нет Windows-SDK и NuGet —
локальная сборка невозможна, верификация только через Actions.

## Что реализовано

### Проект и сборка
- `src/Nexus/Nexus.csproj`: WPF + WinForms, `net10.0-windows10.0.19041.0`,
  иконка из `Assets/Nexus.ico`, версия 0.2.0, без внешних NuGet-зависимостей
  (только рамка .NET).
- `installer/Nexus.iss`: Inno Setup, AppId сохранён от 0.1.0
  `{AF9839C7-9B3C-49E9-AB74-26F434F9A651}`, русский язык, обновление поверх,
  ярлыки, задача автозапуска, wizard-изображения из `installer/*.bmp`.
- `.github/workflows/build.yml`: restore → build → test → publish (self-contained
  win-x64 single-file) → Nexus-Portable.zip → Inno → SHA256SUMS.txt → артефакты →
  пре-релиз `v0.2.0-alpha.<run>.<attempt>` (без перезаписи релизов).
- `tests/Nexus.Tests`: xunit — миграция/атомарность/импорт-экспорт настроек,
  парсер горячих клавиш, медиа-имена, геометрия, раскладка мини-плеера,
  сравнение версий, клонирование профилей/виджетов.

### Интерфейс
- `MainWindow.xaml(.cs)`: кастомный заголовок (минимизировать/закрыть),
  логотип из геометрии, боковая навигация с группами и подсветкой,
  страница переключается через `App.Navigate`, плавное затухание.
- 13 страниц: Dashboard, Desktop, Widgets, Taskbar, Music, Audio, Appearance,
  Wallpapers, Profiles, Hotkeys, Settings, Updates, About — все с рабочими
  настройками (без декоративных).
- `App.xaml`: DataTemplates VM→View; `Base.xaml`: кнопки/инпуты/карточки/тумблеры.
- `Helpers/Converters.cs`: BoolToVis, IntEq.

### Мини-плеер и плеер
- `TaskbarOverlayWindow(.cs)`: прозрачное окно на панели задач
  (WS_EX_TOOLWINDOW, без фокуса, клик-сквозь вне элементов, HTCLIENT только на
  элементах), обложка 36px, прогресс, транспорт, громкость, устройство,
  Esc/ПКМ/колесо/СКМ, автоскрытие (игры/FullscreenHelper), слежение за
  перезапуском Explorer (TaskbarCreated), акрил через BlurService.
- `PlayerPopupWindow(.cs)`: расширенный плеер над панелью — обложка,
  перемотка (при поддержке источником), громкость, источники, устройство.
- `MediaService`: GSMTC-сессии, снапшоты в UI, кэш обложек
  `%LOCALAPPDATA%\NexusDesktop\Cache\Covers`.

### Аудио
- `CoreAudioInterop`: IMMDeviceEnumerator/IMMDevice/ISessionControl2/IAudioEndpointVolume.
- `PolicyConfigInterop`: IPolicyConfig COM (изолирован в `AudioService`).
- `AudioService`: список устройств, переключение A/B, громкость/мьют,
  авто-режим при ручной смене, уведомление.

### Рабочий стол и виджеты
- `WidgetRegistry` + `WidgetManager` + `WidgetWindow` + `WidgetSettingsWindow`.
- 7 виджетов с реальными данными: Clock, Music, Audio, System (CPU/RAM),
  Notes, QuickLaunch, Network (GetIfTable).
- Z-порядок через SetWindowPos «выше desktop», редактирование Ctrl+Alt+E,
  снап по сетке, дубликат, удаление, масштаб, прозрачность.

### Прочее
- `HotkeyService` (WM_HOTKEY + Parser, конфликты → уведомление),
  `TrayService` (одна иконка, закрыть=свернуть, --tray, автозапуск),
  `ThemeService` (7 тем из XAML, сброс на лету),
  `SettingsService` (v1→v2 миграция, бэкапы, атомарная запись, .nexus),
  `AutostartService`, `TaskbarService`, `BlurService`, `ToastService`.

## Как проверить вручную (после сборки в Actions)

1. Установить `Nexus-Setup.exe` поверх 0.1.0 → настройки сохранились,
   часы-виджет переехал (миграция), в трее одна иконка.
2. `Nexus.exe --tray` → окно не мелькает.
3. Мини-плеер: появляется после запуска плеера, обложка/название/прогресс
   живые; колесо меняет громкость; ПКМ открывает настройки; Esc закрывает;
   в полноэкранной игре исчезает; после перезапуска Explorer возвращается.
4. Расширенный плеер: перемотка, громкость, выбор устройства.
5. Ctrl+Alt+S: смена аудиоустройства, уведомление, авто-режим, иконка в трее.
6. Ctrl+Alt+E: редактирование виджетов (drag, resize, сетка, дубликат).
7. Темы: переключение без перезапуска; профили: сохранить/применить.
8. Экспорт/импорт Nexus-Backup.nexus; сброс настроек.
9. Горячие: конфликт показывается, комбинация переназначается.

## Ограничения

- Рекомендуется один экземпляр (mutex).
- Акрил панели задач зависит от состояния DWM; при недоступности используется
  полупрозрачный фон с акцентной границей (не выдаётся за системный).
- Режимы «Без уведомлений»/«Отключить виджеты» в игровом режиме применяются
  при старте и переключении профиля (полная автоматизация — следующий этап).
- Стиль окон игр определяется по классам/стилям (FSOCK, UnityWndClass,
  SDL_app, UnnamedWindow, Chrome_WidgetWin_1) — 100% покрытие не гарантируется.

## Следующий этап (после зелёного CI)

- Зелёный workflow и пре-релиз; правки по логам CI.
- Ручная проверка сценариев выше на Windows 10/11.
- Полировка: Live Visual Tree, синхронизация уведомлений о звуке,
  автоматизация правил игрового режима.
