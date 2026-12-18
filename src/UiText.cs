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

    /// <summary>Translates text blocks that were written in either language. The first text is remembered.</summary>
    public static void Apply(DependencyObject root)
    {
        if (root is TextBlock block)
        {
            if (block.Tag is not string original)
            {
                original = block.Text;
                block.Tag = original;
            }

            if (!string.IsNullOrEmpty(original))
                block.Text = T(original);
        }
        else if (root is Window window && window.Tag is string title)
        {
            window.Title = T(title);
        }

        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
            Apply(VisualTreeHelper.GetChild(root, i));
    }
}
