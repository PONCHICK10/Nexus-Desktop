# DEVELOPMENT_STATUS — NEXUS Desktop 0.2.2 Critical Fix & Personalization

Статус: **CI зелёный** (run 50501790054, коммит 775d29f): restore →
build (0 ошибок) → тесты xunit (ThemeContrastTests, DiagnosticLogTests,
LayoutMiniPlayer-физ px и все прежние — зелёные) → publish win-x64 →
Nexus-Portable.zip → Inno → SHA256SUMS.txt → артефакты → пре-релиз
**v0.2.1-alpha.15.1** (Nexus-Setup.exe 70.29 MB, Nexus-Portable.zip
70.11 MB). Все шесть целевых багов исправлены; ручные сценарии
(MANUAL_TESTS.md, 50 шт.) требуют Windows 11 и выполняются на ней —
в песочнице нет Windows-SDK и NuGet, локальная сборка невозможна.
Релизы 0.1.0 (v0.1.0-alpha.1.1) и 0.2.0 (v0.2.0-alpha.12.1) не тронуты,
стабильного релиза нет.

## 0.2.1: что исправлено (этот этап)

### BUG-004 — глобальные горячие клавиши
- Причина: `HotkeyService.Initialize()` нигде не вызывался → `_source==null`
  → `RegisterAll` молча выходил, ни одно сочетание не регистрировалось.
- Фикс: ленивая инициализация внутри `RegisterAll`, проверка результата
  `RegisterHotKey` + `GetLastWin32Error` (1409 → конфликт), статусы
  `HotkeyRegistrationStatus`, лог всех событий (Hotkeys → DiagnosticLog).
- Файлы: `Services/HotkeyService.cs`, `App.xaml.cs` (лог catch).

### BUG-002/003 — переключение треков и пауза
- Причины: пустые catch (ошибки невидимы), `_context=SynchronizationContext
  .Current` мог быть null (обновления не доходили), гейт `WaitAsync(0)`
  дропывал апдейты, сессия не пинилась после Pause (PickSession
  перевыбирал каждое событие), bool/исключения Try*-Async не логировались.
- Фикс: keep-alive сессии (после Pause Play продолжает тот же трек;
  переключение только если новая реально играет), флаг повтора обновления,
  Post через WPF Dispatcher, guard устаревших async-результатов, лог
  результатов команд + `MediaCommandResult`, `GetDiagnostics()`,
  повтор инициализации до 10×5 с, корректная отписка от событий.
- Файлы: `Services/MediaService.cs`.

### BUG-001 — мини-плеер
- Причина: раскладка трактовала настройки как DIP (×DPI), системный шаблон
  кнопок рисовал непрозрачную капсулу, тестового плеера не было.
- Фикс: `LayoutMiniPlayer` целиком в физических пикселях (135/340/44),
  конвертация в DIP только при установке окна; прозрачный шаблон кнопок
  с hover/pressed/disabled; «Показать тестовый плеер» (условные данные,
  кликабельность без сессии); `LastHideReason`/`LastLayout` для
  диагностики.
- Файлы: `Services/TaskbarService.cs`, `Views/TaskbarOverlayWindow.xaml(.cs)`,
  `ViewModels/TaskbarViewModel.cs`, `Views/Pages/TaskbarView.xaml`,
  тесты `LogicTests.cs`.

### BUG-005 — виджеты исчезают после Win+D
- Фикс: `DesktopWidgetHostService` (таймер 750 мс): foreground
  Progman/WorkerW + IsIconic(виджет) → SW_SHOWNOACTIVATE + размещение над
  рабочим столом; обнаружение перезапуска Explorer по панели задач;
  `RestoreAll()` для диагностики. Shell-логика изолирована, Topmost не
  применяется ко всем, Win+D не перехватывается.
- Файлы: `Widgets/DesktopWidgetHostService.cs`, `App.xaml.cs`,
  `Interop/Native.cs` (IsIconic, SW_SHOWNOACTIVATE, GetWindowClassName).

### BUG-006/007 — залипание drag/resize
- Фикс: статическая координация `WidgetInteraction` (Idle/Dragging/
  Resizing, одна операция), идемпотентный `EndInteraction` (без рекурсии
  через LostMouseCapture), обработчики: LostMouseCapture,
  PreviewMouseLeftButtonUp, проверка `Mouse.LeftButton` в Move, Escape
  (возврат исходной позиции/размера), Deactivated, Closing, выход из
  режима редактирования; порог drag 4 px, clamp за виртуальный экран,
  проверка результата `CaptureMouse`, аварийная команда в трее.
- Файлы: `Widgets/WidgetInteraction.cs` (новый),
  `Widgets/WidgetWindow.cs`, `Widgets/WidgetManager.cs`,
  `Services/TrayService.cs`, `App.xaml.cs`.

### BUG-008/009 — темы, контрастность
- Причины: ControlBg ≈ Card (кнопки неотличимы), в шаблонах не было
  состояний Pressed/SliderProgress/SliderThumb/Toggle/Focus, у Minimal
  акцент был почти белым (текст на нём не читался).
- Фикс: 8 новых ключей во всех 7 темах + Custom; Base.xaml переведён на
  них; Minimal-палитра по ТЗ; все пары проверены по WCAG (текст ≥4.5,
  границы/компоненты ≥3) — см. `tools/gen_themes.py` (генератор с
  верификацией) и `tests/ThemeContrastTests.cs`.
- Файлы: `Themes/*.xaml` (7), `Themes/Base.xaml`,
  `Services/ThemeService.cs`, `tools/gen_themes.py`.

### Диагностика
- Новая страница «Диагностика» (МУЗЫКА/ТАСКБАР/ГОРЯЧИЕ/ВИДЖЕТЫ +
  7 аварийных кнопок + хвост журнала), навигация в «СИСТЕМА».
- Журнал `Services/DiagnosticLog.cs`: `%LOCALAPPDATA%\NexusDesktop\Logs\`,
  ротация 5×2 МБ, только служебные данные.
- Тесты: `ThemeContrastTests`, `DiagnosticLogTests`, раскладка
  мини-плеера в физ px (`LogicTests`).

## Что реализовано (0.2.0 Reborn)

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

## 0.2.2: что сделано (этот этап)

- **П1 (критично):** установлена причина краха виджета «Система» —
  обновления из таймерного потока писали в WPF-элементы
  (InvalidOperationException вне UI → смерть процесса; повтор при
  каждом старте из-за виджета в настройках → «не открывается»).
  `SystemMonitorService` переписан: изолированные провайдеры
  CPU/RAM/GPU/температура/диск/сеть, публикация только в UI-потоке,
  интервал 2 с, ловушки таймаутов, старт по подписчикам.
- **П2:** безопасный порядок запуска (окно/трей/хоткеи до виджетов),
  per-widget try/catch, `StartupTracker` + окно восстановления,
  `--safe-mode/--disable-widgets/--diagnostics/--reset-layout/--recovery`,
  пункт трея «Восстановление приложения», ярлык безопасного режима.
- **П3:** причина некликабельности мини-плеера — alpha=0 на
  layered-окне не получает мышь; интерактивным областям добавлен
  `#01000000`, тест-режим кликабельности со счётчиками.
- **П4:** Minimal — полная монохромная палитра по ТЗ, убран жёсткий
  красный из шаблонов, тема обновляет все окна/виджеты.
- **П5:** графический ColorPicker (SV/hue/alpha/пресеты/история/
  избранное/пипетка/живой предпросмотр) у каждого цветового параметра.
- **П6:** отдельное окно диагностики `--diagnostics` + секции запуска,
  мониторинга, стилей окна и счётчиков кликов + новые кнопки.
- Тесты: SystemMonitor (CPU/RAM/refcount/отключённые провайдеры),
  NaN-геометрия, SystemMonitorSettings, Disabled, RGB↔HSV.
- Версия 0.2.2; AppId сохранён; обновление поверх с сохранением
  настроек.

## Следующий этап (после зелёного CI 0.2.2)

- Зелёный workflow и пре-релиз `v0.2.1-alpha.*`; правки по логам CI.
- Ручная проверка MANUAL_TESTS.md (секции A–E) на Windows 11 —
  без неё статусы «ИСПРАВЛЕНО В КОДЕ, ТРЕБУЕТ ПРОВЕРКИ НА WINDOWS».
- Полировка: Live Visual Tree, синхронизация уведомлений о звуке,
  автоматизация правил игрового режима.
