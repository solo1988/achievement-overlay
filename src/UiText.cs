using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AchievementOverlay;

/// <summary>
/// UI language, separate from the achievement-text language. The default is Russian.
/// A string is stored the first time it is seen, so switching language can go back.
/// </summary>
public static class UiText
{
    public const string Russian = "ru";
    public const string English = "en";

    private static readonly Dictionary<string, string> ToRussian = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> ToEnglish = new(StringComparer.Ordinal);

    static UiText()
    {
        void Pair(string en, string ru)
        {
            ToRussian[en] = ru;
            ToRussian[ru] = ru;
            ToEnglish[ru] = en;
            ToEnglish[en] = en;
        }

        Pair("General", "Общие");
        Pair("Startup, and the shortcuts that open achievement lists.", "Запуск и сочетания клавиш, которые открывают списки достижений.");
        Pair("Start with Windows", "Запускать с Windows");
        Pair("Runs the overlay in the tray at sign-in. Kept in the registry rather than in config.json.", "Запускает программу в трее при входе. Хранится в реестре, а не в config.json.");
        Pair("Show recent achievements", "Недавние достижения");
        Pair("How many to show", "Сколько показывать");
        Pair("Most recent unlocks in that panel, 1 to 20.", "Сколько последних открытий в этой панели, от 1 до 20.");
        Pair("Current game achievements", "Достижения текущей игры");
        Pair("All games", "Все игры");
        Pair("Панель и геймпад", "Панель и геймпад");
        Pair("Panel and gamepad", "Панель и геймпад");
        Pair("Геймпад", "Геймпад");
        Pair("Gamepad", "Геймпад");
        Pair("Notifications", "Уведомления");
        Pair("Folders", "Папки");
        Pair("Advanced", "Дополнительно");
        Pair("Sync", "Синхронизация");
        Pair("Achievement text", "Текст достижений");
        Pair("UI language", "Язык интерфейса");
        Pair("Русский or English for the app itself. Achievement names are chosen separately.", "Русский или English для самой программы. Названия достижений выбираются отдельно.");
        Pair("Backdrop opacity", "Прозрачность фона панели");
        Pair("How dark the scrim is behind the panel, from 40% to 95%.", "Насколько тёмный слой за панелью, от 40% до 95%.");
        Pair("Panel size", "Размер панели");
        Pair("Scales the in-game panel, from 85% to 130%.", "Масштаб игровой панели, от 85% до 130%.");
        Pair("Default filter", "Фильтр по умолчанию");
        Pair("Which achievement list the panel opens on.", "Какой список панель открывает сразу.");
        Pair("Remember last", "Запоминать последний");
        Pair("External links", "Внешние ссылки");
        Pair("URL templates. Placeholders: {game} {slug} {slug_underscore} {appid} {achievement} {query}.", "Шаблоны адресов. Подстановки: {game} {slug} {slug_underscore} {appid} {achievement} {query}.");
        Pair("Save", "Сохранить");
        Pair("Cancel", "Отмена");
        Pair("Settings", "Настройки");
        Pair("Show recent achievements", "Показать недавние достижения");
        Pair("Pause notifications", "Пауза уведомлений");
        Pair("Resume notifications", "Снова показывать уведомления");
        Pair("Add game…", "Добавить игру…");
        Pair("Settings…", "Настройки…");
        Pair("Report a problem…", "Сообщить о проблеме…");
        Pair("Open config/logs location", "Открыть папку настроек и журнала");
        Pair("Exit", "Выход");
        Pair("Press Esc to hide", "Нажмите Esc, чтобы скрыть");
        Pair("Recent achievements", "Недавние достижения");
        Pair("Gearhead", "Механик");
        Pair("Achievement Connoisseur", "Знаток достижений");
        Pair("Add game", "Добавить игру");
        Pair("Next", "Далее");
        Pair("Browse for folder", "Выбрать папку");
        Pair("Advanced options", "Дополнительные параметры");
        Pair("Show", "Показать");
        Pair("Hide", "Скрыть");
        Pair("Ачивки", "Ачивки");
        Pair("Achievements", "Ачивки");
        Pair("Полезное", "Полезное");
        Pair("Useful", "Полезное");
        Pair("Карты", "Карты");
        Pair("Maps", "Карты");
        Pair("Путеводители", "Путеводители");
        Pair("Guides", "Путеводители");
        Pair("Неполученные", "Неполученные");
        Pair("Полученные", "Полученные");
        Pair("Все", "Все");
        Pair("Собрать", "Собрать");
        Pair("Обновить", "Обновить");
        Pair("Open in browser", "Открыть в браузере");
        Pair("All achievements unlocked", "Все достижения получены");
        Pair("Все достижения получены", "Все достижения получены");
        Pair("App and game", "Программа и игра");
        Pair("App config", "Настройки");
        Pair("Log", "Журнал");
        Pair("Achievement schema", "Схема достижений");
        Pair("Save file", "Файл сохранений");
        Pair("left out", "не включено");
        Pair("Include", "Включить");
        Pair("Game", "Игра");
        Pair("Add Windows Defender exclusions for these folders so GBE isn't blocked?\r\n\r\n", "Добавить исключения Windows Defender для этих папок, чтобы GBE не блокировался?\r\n\r\n");
        Pair("Add Defender exclusions?", "Добавить исключения Defender?");
        Pair("No steam_api64.dll / steam_api.dll found under this folder. Pick the game's install folder. This wizard configures Steam games only — other emulators are tracked automatically once they write to the GSE Saves folder.", "В этой папке нет steam_api64.dll / steam_api.dll. Укажите папку установки игры. Мастер настраивает только Steam — другие эмуляторы отслеживаются сами, когда пишут в GSE Saves.");
        Pair("Save", "Сохранить");
        Pair("Cancel", "Отмена");
        Pair("▶  Show me", "▶  Показать");
        Pair("Browse", "Обзор");
        Pair("Change", "Изменить");
        Pair("Remove", "Удалить");
        Pair("+  Add folder", "+  Добавить папку");
        Pair("Built-in sound", "Встроенный звук");
        Pair("Custom file", "Свой файл");
        Pair("% of screen width", "% ширины экрана");
        Pair("Pixels", "Пиксели");
        Pair("Show", "Показать");
        Pair("Hide", "Скрыть");
        Pair("Copy", "Копировать");
        Pair("Save as…", "Сохранить как…");
        Pair("Close", "Закрыть");
        Pair("Back", "Назад");
        Pair("Details", "Подробности");
        Pair("Game folder:", "Папка игры:");
        Pair("Steam AppID:", "Steam AppID:");
        Pair("Download the latest GBE release", "Скачать последний выпуск GBE");
        Pair("Detecting…", "Определение…");
        Pair("Choose a valid game folder.", "Укажите существующую папку игры.");
        Pair("Browse for folder", "Выбрать папку");
        Pair("Advanced options", "Дополнительные параметры");
        Pair("Select game folder", "Выберите папку игры");
        Pair("Steam AppID", "Steam AppID");
        Pair("Steam Web API key", "Ключ Steam Web API");
        Pair("Hidden achievements", "Скрытые достижения");
        Pair("Ready to add", "Готово к добавлению");
        Pair("Adding game…", "Добавление игры…");
        Pair("GBE release folder", "Папка выпуска GBE");
        Pair("Back up the original Steam library (recommended)", "Сохранить исходную библиотеку Steam (рекомендуется)");
        Pair("Add Defender exclusions?", "Добавить исключения Defender?");
        Pair("Achievement Overlay — Report a problem", "Achievement Overlay — Сообщить о проблеме");
        Pair("Text & appearance", "Текст и вид");
        Pair("Timing & sound", "Время и звук");
        Pair("Each game's own settings", "Свои настройки каждой игры");
        Pair("Startup, and the shortcuts that open achievement lists.", "Запуск и сочетания клавиш, которые открывают списки достижений.");
        Pair("Start with Windows", "Запускать с Windows");
        Pair("Runs the overlay in the tray at sign-in. Kept in the registry rather than in config.json.", "Запускает программу в трее при входе. Хранится в реестре, а не в config.json.");
        Pair("Click the field, then press a combination — it's recorded, not typed, so you can take one another app already owns. Backspace clears it; the tray menu still opens the panel.", "Щёлкните поле и нажмите сочетание — оно записывается, а не набирается. Backspace очищает его; меню трея по-прежнему открывает панель.");
        Pair("Click the field, then press a combination. Opens the full list for the game that is running. Backspace clears it; the tray menu still opens the list.", "Щёлкните поле и нажмите сочетание. Открывает полный список запущенной игры. Backspace очищает его; меню трея по-прежнему открывает список.");
        Pair("Click the field, then press a combination. Opens every tracked game. Backspace clears it; the tray menu still opens the window.", "Щёлкните поле и нажмите сочетание. Открывает все отслеживаемые игры. Backspace очищает его; меню трея по-прежнему открывает окно.");
        Pair("What a popup says, how it's drawn, and how long it stays. Show me fires a real one; saving applies everything at once.", "Что пишет всплывающее окно, как оно выглядит и сколько держится. «Показать» запускает настоящее; сохранение применяет всё сразу.");
        Pair("Achievement text", "Текст достижений");
        Pair("Lists only the languages your games carry. Anything missing falls back to english.", "Только языки, которые есть у ваших игр. Если перевода нет, берётся english.");
        Pair("Font", "Шрифт");
        Pair("A shortlist of families that cover the languages above.", "Короткий список шрифтов, в которых есть нужные языки.");
        Pair("Popup size", "Размер окна");
        Pair("Scales text, icon and padding together — reach for this if notifications read too small. A share of the screen adapts to the monitor; pixels pin one width.", "Масштабирует текст, значок и отступы вместе. Доля экрана подстраивается под монитор; пиксели фиксируют ширину.");
        Pair("Popup background", "Фон окна");
        Pair("The panel behind the text. Text colours are derived from it, so a light background flips them to dark.", "Подложка под текстом. Цвет текста считается из неё, поэтому светлый фон делает текст тёмным.");
        Pair("Opacity", "Непрозрачность");
        Pair("Popup position", "Положение окна");
        Pair("Where popups appear, and where the recent achievements panel stacks from. Relative to the display, not to the game's own window.", "Где появляются окна и откуда растёт список недавних. Относительно экрана, а не окна игры.");
        Pair("Display duration", "Длительность");
        Pair("How long it stays on screen, 1 to 30 seconds.", "Сколько окно остаётся на экране, от 1 до 30 секунд.");
        Pair("Play a sound on unlock", "Звук при получении");
        Pair("Plays once per achievement, alongside the popup.", "Один раз на достижение, вместе с окном.");
        Pair("Show progress updates", "Показывать прогресс");
        Pair("When a progressive achievement gains progress (before it unlocks), show a popup with the current value and a progress bar. Unlock popups are always shown.", "Когда прогресс растёт до получения, показать окно со значением и шкалой. Окно получения показывается всегда.");
        Pair("Use each game's own overlay settings", "Брать настройки оверлея из игры");
        Pair("Some games arrive with an unlock sound, font or duration already set in their steam_settings folder. Those are used for that game; everything above still covers the rest.", "У части игр в steam_settings уже заданы звук, шрифт или длительность. Они используются для этой игры; остальное берётся отсюда.");
        Pair("Where games live, and where the emulator writes unlocks.", "Где лежат игры и куда эмулятор пишет открытия.");
        Pair("Game folders", "Папки игр");
        Pair("Scanned for games with a steam_appid.txt and a steam_settings/achievements.json.", "Ищутся игры со steam_appid.txt и steam_settings/achievements.json.");
        Pair("GSE Saves folders", "Папки GSE Saves");
        Pair("Watched for unlocks. At least one has to exist, or the app won't start. Variables like %appdata% are kept as written.", "Следим за открытиями. Хотя бы одна папка должна существовать, иначе программа не запустится. Переменные вроде %appdata% сохраняются как написаны.");
        Pair("Keys the Add game wizard asks for once and reuses. Both are stored in plain text in config.json.", "Ключи, которые мастер добавления игры спрашивает один раз. Оба хранятся в config.json открытым текстом.");
        Pair("Firecrawl API key", "Ключ Firecrawl API");
        Pair("optional", "необязательно");
        Pair("Send unlocks", "Отправлять открытия");
        Pair("Endpoint", "Адрес");
        Pair("User ID", "ID пользователя");
        Pair("Time offset (hours)", "Сдвиг времени (часы)");
        Pair("Posts a new unlock to a server you choose. Nothing is sent until this is turned on.", "Отправляет новое открытие на выбранный сервер. Пока выключатель выключен, ничего не уходит.");
        Pair("Custom colour", "Свой цвет");
        Pair("drive not connected — kept, skipped for now", "диск не подключён — запись сохранена и пока пропущена");
        Pair("no games with achievement metadata found", "игры с данными достижений не найдены");
        Pair("1 game with achievement metadata", "1 игра с данными достижений");
        Pair("games with achievement metadata", "игр с данными достижений");
        Pair("not found — nothing will be watched here", "не найдено — здесь не за чем следить");
        Pair("found", "найдено");
        Pair("Add at least one GSE Saves folder — the app has nothing to watch without one, and won't start.", "Добавьте хотя бы одну папку GSE Saves — иначе программе не за чем следить, и она не запустится.");
        Pair("Choose a sound file, or select the built-in sound.", "Выберите файл звука или встроенный звук.");
        Pair("The endpoint has to be an http or https address.", "Адрес должен начинаться с http или https.");
        Pair("User ID has to be a whole number.", "ID пользователя должен быть целым числом.");
        Pair("Time offset has to be a whole number of hours. 3 is the usual value.", "Сдвиг времени — целое число часов. Обычно 3.");
        Pair("'{shortcut}' is already in use by another application, so it won't open {what}.\r\n\r\nPick a different combination in Settings, or use the tray menu.", "'{shortcut}' уже занято другим приложением и не откроет {what}.\r\n\r\nВыберите другое сочетание в настройках или пользуйтесь меню трея.");
        Pair("Could not change the Windows startup entry:", "Не удалось изменить автозапуск Windows:");
        Pair("No games found. Add a game, or run one once so its GSE Saves folder appears, then try again.", "Игры не найдены. Добавьте игру или запустите её один раз, чтобы появилась папка GSE Saves, и попробуйте снова.");
        Pair("Could not copy — another program is holding the clipboard.", "Не удалось скопировать — буфер занят другой программой.");
        Pair("Could not build the report — see overlay.log.", "Не удалось собрать отчёт — смотрите overlay.log.");
        Pair("Read each part before you send this file. Attaching it to a GitHub issue publishes it: on a public repository anyone can read an uploaded file without a GitHub account, and GitHub uploads it the moment you drop it in, before you post the comment.", "Прочитайте каждую часть, прежде чем отправлять файл. Вложение в issue на GitHub публикует его: в открытом репозитории файл читается без учётной записи, и GitHub загружает его сразу, ещё до отправки комментария.");
        Pair("✓ Game added. The overlay is now tracking it.", "✓ Игра добавлена. Оверлей уже её отслеживает.");
        Pair("✗ Windows Defender blocked GBE — see the options above.", "✗ Windows Defender заблокировал GBE — смотрите параметры выше.");
        Pair("Defender exclusions added — continuing…", "Исключения Defender добавлены — продолжаем…");
        Pair("Defender exclusion cancelled — administrator approval was declined.", "Исключение Defender отменено — права администратора не дали.");
        Pair("Windows will ask for administrator approval, then adding the game continues automatically.", "Windows запросит права администратора, затем добавление игры продолжится само.");
    }

    public static string Language { get; private set; } = Russian;

    public static bool IsRussian => !string.Equals(Language, English, StringComparison.OrdinalIgnoreCase);

    public static void SetLanguage(string? language)
    {
        Language = string.Equals(language, English, StringComparison.OrdinalIgnoreCase) ? English : Russian;
    }

    public static string T(string? source)
    {
        if (string.IsNullOrEmpty(source))
            return source ?? "";
        var table = IsRussian ? ToRussian : ToEnglish;
        return table.TryGetValue(source, out var translated) ? translated : source;
    }

    public static string GearheadTitle() => T("Gearhead");

    public static string GearheadDescription(string gameName)
        => IsRussian ? $"Настроить отслеживание достижений для\n{gameName}" : $"Configure achievement tracking for\n{gameName}";

    public static string ConnoisseurTitle() => T("Achievement Connoisseur");

    public static readonly DependencyProperty OriginalProperty = DependencyProperty.RegisterAttached(
        "Original", typeof(string), typeof(UiText));

    /// <summary>
    /// Translates text, button and tab content, and the window title. The first string is remembered,
    /// so a later switch back to English restores it. Walks both trees: a button's content is logical,
    /// and some generated children only appear in the visual tree after load.
    /// </summary>
    public static void Apply(DependencyObject root)
    {
        var seen = new HashSet<DependencyObject>();
        void Walk(DependencyObject node)
        {
            if (!seen.Add(node))
                return;
            Translate(node);
            foreach (var child in LogicalTreeHelper.GetChildren(node))
            {
                if (child is DependencyObject logical)
                    Walk(logical);
            }

            var count = VisualTreeHelper.GetChildrenCount(node);
            for (var i = 0; i < count; i++)
                Walk(VisualTreeHelper.GetChild(node, i));
        }

        Walk(root);
    }

    private static void Translate(DependencyObject node)
    {
        if (node is Window window)
            Assign(window, Window.TitleProperty, window.Title);
        if (node is TextBlock block)
            Assign(block, TextBlock.TextProperty, block.Text);
        if (node is HeaderedContentControl header && header.Header is string headerText)
            Assign(header, HeaderedContentControl.HeaderProperty, headerText);
        if (node is ContentControl content && content.Content is string contentText)
            Assign(content, ContentControl.ContentProperty, contentText);
    }

    private static void Assign(DependencyObject target, DependencyProperty property, string current)
    {
        var original = target.GetValue(OriginalProperty) as string;
        if (original == null)
        {
            if (string.IsNullOrEmpty(current))
                return;
            target.SetValue(OriginalProperty, current);
            original = current;
        }

        var translated = T(original);
        if (!string.Equals(current, translated, StringComparison.Ordinal))
            target.SetValue(property, translated);
    }
}
