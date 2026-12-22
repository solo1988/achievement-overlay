using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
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
        Pair("Open overlay on startup", "Открывать оверлей при запуске");
        Pair("Opens the overlay library shortly after the tray starts, once the desktop has settled.", "Открывает библиотеку оверлея вскоре после запуска в трее, когда рабочий стол уже готов.");
        Pair("Library", "Библиотека");
        Pair("Games", "Игры");
        Pair("Archive", "Архив");
        Pair("Overview", "Обзор");
        Pair("Play", "Играть");
        Pair("Choose .exe", "Выбрать .exe");
        Pair("Change .exe", "Изменить .exe");
        Pair("Reset .exe", "Сбросить .exe");
        Pair("No executable", "Нет .exe");
        Pair("Loading from Steam…", "Загрузка данных из Steam…");
        Pair("Could not load Steam store details", "Не удалось загрузить описание из Steam");
        Pair("Retry", "Повторить");
        Pair("Close", "Закрыть");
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
        Pair("Refresh games", "Обновить список игр");
        Pair("Game list refreshed. Found: {0}, new: {1}.", "Список игр обновлён. Найдено: {0}, новых: {1}.");
        Pair("Could not refresh the game list — see overlay.log.", "Не удалось обновить список игр — смотрите overlay.log.");
        Pair("Add game…", "Добавить игру…");
        Pair("Settings…", "Настройки…");
        Pair("Report a problem…", "Сообщить о проблеме…");
        Pair("Open config/logs location", "Открыть папку настроек и журнала");
        Pair("Exit", "Выход");
        Pair("Press Esc to hide", "Нажмите Esc, чтобы скрыть");
        Pair("Recent achievements", "Недавние достижения");
        Pair("Gearhead", "Механик");
        Pair("Achievement Connoisseur", "Знаток достижений");
        Pair("Install and configure Achievement Overlay", "Установить и настроить Achievement Overlay");
        Pair("Playtime:", "Время в игре:");
        Pair("Useful links", "Ссылки для Полезного");
        Pair("Use hidden WebView2 for JS-protected sites (MapGenie, etc.)", "Использовать скрытый WebView2 для сайтов с JS-защитой (MapGenie и др.)");
        Pair("Use r.jina.ai fallback if WebView2 fails", "Использовать запасной сервис r.jina.ai при сбое WebView2");
        Pair("Use game artwork as overlay background", "Использовать изображение игры для фона");
        Pair("Shows the focused game's Steam artwork behind the overlay and on the library tiles. The selected background changes with the focused game. The backdrop opacity still controls how much shows through.", "Показывает изображение выбранной игры из Steam за оверлеем и на плитках библиотеки. Фон меняется вместе с выбранной игрой. Прозрачность фона по-прежнему задаёт, насколько оно видно.");
        Pair("If the hidden browser does not return the page, the same address is requested through r.jina.ai.", "Если скрытый браузер не вернул страницу, тот же адрес запрашивается через r.jina.ai.");
        Pair("When a site answers with a JavaScript challenge, the page is opened in a hidden browser. Turn this off to skip that and use Firecrawl if a key is saved.", "Если сайт отвечает проверкой JavaScript, страница открывается в скрытом браузере. Выключите это, чтобы пропустить браузер и использовать Firecrawl, если ключ сохранён.");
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
        Pair("Shut down computer", "Выключение компьютера");
        Pair("Sleep", "Спящий режим");
        Pair("Power", "Питание");
        Pair("Choose an action", "Выберите действие");
        Pair("Open the power menu", "Открыть меню выключения компьютера");
        Pair("Could not shut down the computer.", "Не удалось выключить компьютер.");
        Pair("Could not put the computer to sleep.", "Не удалось перевести компьютер в спящий режим.");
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
        Pair("Achievement Overlay — Settings", "Achievement Overlay — Настройки");
        Pair("Fetches achievement schemas and icons while adding a game. Get one at steamcommunity.com/dev/apikey — it's only needed during that, so you can revoke it straight after.", "Нужен, чтобы при добавлении игры получить схему достижений и значки. Ключ выдаётся на steamcommunity.com/dev/apikey — он нужен только на это время, потом его можно отозвать.");
        Pair("Fills in hidden-achievement descriptions from SteamDB. Leave it empty and those stay as placeholders.", "Заполняет описания скрытых достижений со SteamDB. Если оставить пустым, останутся заглушки.");
        Pair("Posts each new unlock in the background. The popup does not wait for the server. Only unlocks that happen while this is on are sent. One that fails is kept and tried again later, including after a restart. One the server has already accepted is not sent again.", "Отправляет каждое новое открытие в фоне. Окно не ждёт ответа сервера. Уходят только открытия, случившиеся пока выключатель включён. Неудачная отправка сохраняется и повторяется позже, в том числе после перезапуска. То, что сервер уже принял, повторно не отправляется.");
        Pair("Where the unlock is posted. Leave it as the default to use the same server the previous listener called.", "Куда отправляется открытие. Оставьте значение по умолчанию, чтобы использовать тот же сервер, что и прежняя программа.");
        Pair("Sent as user_id, a whole number. The server uses it to tell your unlocks from someone else's.", "Передаётся как user_id, целое число. По нему сервер отличает ваши открытия от чужих.");
        Pair("Added to the time recorded in the unlock file. 3 matches the previous listener, which added three hours. 0 sends the time unchanged.", "Прибавляется к времени в файле открытий. 3 совпадает с прежней программой, которая добавляла три часа. 0 отправляет время как есть.");
        Pair("Top left", "Слева сверху");
        Pair("Top centre", "Сверху по центру");
        Pair("Top right", "Справа сверху");
        Pair("Bottom left", "Слева снизу");
        Pair("Bottom centre", "Снизу по центру");
        Pair("Bottom right", "Справа снизу");
        Pair("None of these GSE Saves folders exist:\r\n\r\n", "Ни одна из этих папок GSE Saves не существует:\r\n\r\n");
        Pair("Sound file not found:\r\n\r\n", "Файл звука не найден:\r\n\r\n");
        Pair("Select the built-in sound to use the default.", "Выберите встроенный звук, чтобы использовать звук по умолчанию.");
        Pair("could not be scanned:", "не удалось просмотреть:");
        Pair("could not be read:", "не удалось прочитать:");
        Pair("game folder inside", "папка игры внутри");
        Pair("game folders inside", "папок игр внутри");
        Pair("'{shortcut}' is assigned to both {a} and {b}. Each one needs its own combination.", "'{shortcut}' назначено и {a}, и {b}. Каждому нужно своё сочетание.");
        Pair("recent achievements", "недавние достижения");
        Pair("current game", "текущая игра");
        Pair("all games", "все игры");
        Pair("Config file not found", "Файл конфигурации не найден");
        Pair("Config file is invalid", "Файл конфигурации повреждён");
        Pair("Expected config.json next to the executable.", "Ожидался config.json рядом с программой.");
        Pair("Check log file for more details.", "Подробности в файле журнала.");
        Pair("No valid 'gseSavesPaths' directories found.", "Не найдено ни одной существующей папки из gseSavesPaths.");
        Pair("the recent achievements panel", "панель недавних достижений");
        Pair("the current-game list", "список текущей игры");
        Pair("the all-games window", "окно всех игр");
        Pair("the gamepad panel", "панель геймпада");
        Pair("The tool searches the folder you pick — including deeply nested Unreal Engine paths — for the game's Steam library file (steam_api64.dll or steam_api.dll). That file's folder is where the achievement configuration will be written.", "Инструмент ищет в выбранной папке, включая глубоко вложенные пути Unreal Engine, файл библиотеки Steam (steam_api64.dll или steam_api.dll). Конфигурация достижений будет записана в папку этого файла.");
        Pair("This game's AppID couldn't be detected automatically. Every Steam game has a unique numeric ID — for example, 1601580 is Frostpunk 2. You can read it from the game's Steam store URL (the number in store.steampowered.com/app/<id>/) or from SteamDB.", "AppID этой игры не определился сам. У каждой игры Steam есть свой числовой ID — например, 1601580 это Frostpunk 2. Его видно в адресе страницы магазина (число в store.steampowered.com/app/<id>/) или на SteamDB.");
        Pair("Look up a game on SteamDB", "Найти игру на SteamDB");
        Pair("A free personal key tied to your Steam account. The tool uses it to read the game's official achievement schema — names, descriptions, and icon URLs — from Steam's Web API (api.steampowered.com). It's sent only to Steam and saved in this app's config, so you enter it once and reuse it for every game. You don't need to own the game on this account — any valid key can read any game's public achievement list.\r\n\r\nNote: the key is stored unencrypted in config.json. If that's a concern, you can revoke it on the same page right after the game is added — it's only needed while adding a game (you'll just enter a fresh key next time you add one).", "Бесплатный личный ключ, привязанный к аккаунту Steam. Инструмент читает им официальную схему достижений — названия, описания и адреса значков — через Web API Steam (api.steampowered.com). Ключ уходит только в Steam и сохраняется в настройках этой программы, поэтому его вводят один раз. Владеть игрой на этом аккаунте не нужно: любой действующий ключ читает публичный список достижений любой игры.\r\n\r\nКлюч хранится в config.json без шифрования. Если это важно, его можно отозвать на той же странице сразу после добавления игры — он нужен только пока игру добавляют (в следующий раз введёте новый).");
        Pair("Get a Steam Web API key", "Получить ключ Steam Web API");
        Pair("The real text can be fetched from SteamDB, which is behind Cloudflare, so the tool reads it through Firecrawl — a hosted scraper. Create a free account at firecrawl.dev, copy your API key, and paste it below.", "Настоящий текст можно взять со SteamDB, а он за Cloudflare, поэтому инструмент читает его через Firecrawl. Создайте бесплатный аккаунт на firecrawl.dev, скопируйте ключ API и вставьте его ниже.");
        Pair("Leave it blank to skip — hidden achievements will just show a placeholder description.", "Оставьте пустым, чтобы пропустить — у скрытых достижений останется описание-заглушка.");
        Pair("Review the options below, then add the game. The overlay starts tracking it right away — no restart.", "Проверьте параметры ниже и добавьте игру. Оверлей начнёт её отслеживать сразу, перезапуск не нужен.");
        Pair("To track achievements, the overlay replaces the game's Steam library (steam_api64.dll) with GBE's drop-in version. GBE emulates the Steam API locally and records each unlock to a file this app watches, so tracking works without Steam running.\r\n\r\nWith this on, the original library is first copied to steam_api64.dll.original — keep it so you can restore the game's normal Steam integration later (it's also the file the tool reads to generate the interface list GBE needs).", "Чтобы отслеживать достижения, оверлей заменяет библиотеку Steam игры (steam_api64.dll) на версию GBE. GBE эмулирует Steam API локально и записывает каждое открытие в файл, за которым следит эта программа, поэтому Steam может быть не запущен.\r\n\r\nЕсли флажок включён, исходная библиотека сначала копируется в steam_api64.dll.original — сохраните её, чтобы потом вернуть обычную интеграцию со Steam (из неё же инструмент читает список интерфейсов для GBE).");
        Pair("GBE provides the Steam emulator that's copied into the game (and the tool that lists its Steam interfaces). The latest release is downloaded here and reused for future games — you don't need it to play, but keeping it avoids re-downloading.\r\n\r\nUncheck this to reuse a GBE release already in the folder (for example if Windows Defender blocks the download); that's only possible when the folder already contains one.", "GBE — это эмулятор Steam, который копируется в игру (и инструмент, который перечисляет её интерфейсы Steam). Свежий выпуск скачивается сюда и используется для следующих игр. Для игры он не нужен, но сохранённая копия избавляет от повторной загрузки.\r\n\r\nСнимите флажок, чтобы взять выпуск GBE, который уже лежит в папке (например, если Windows Defender блокирует загрузку). Это возможно, только когда в папке он уже есть.");
        Pair("This can take a minute the first time, while the GBE emulator is downloaded.", "В первый раз это может занять минуту, пока скачивается эмулятор GBE.");
        Pair("Guessed {appid} from a Steam store search — please verify it's the right game.", "AppID {appid} угадан поиском в магазине Steam — проверьте, что это нужная игра.");
        Pair("Out of {total} achievements in this game, {hidden} are hidden — Steam leaves their descriptions blank.", "Из {total} достижений этой игры {hidden} скрыты — Steam не отдаёт их описания.");
        Pair("Enter the game's Steam AppID.", "Введите Steam AppID игры.");
        Pair("A Steam Web API key is required.\nGet one at https://steamcommunity.com/dev/apikey", "Нужен ключ Steam Web API.\nЕго можно получить на https://steamcommunity.com/dev/apikey");
        Pair("Couldn't fetch achievements for AppID {appid}:\r\n{message}\r\n\r\nThis usually means a wrong AppID or Steam Web API key. Continue anyway?", "Не удалось получить достижения для AppID {appid}:\r\n{message}\r\n\r\nОбычно это неверный AppID или ключ Steam Web API. Продолжить всё равно?");
        Pair("A Steam emulator configuration already exists here:\r\n\r\n", "Конфигурация эмулятора Steam уже есть здесь:\r\n\r\n");
        Pair("Overwrite it?", "Перезаписать её?");
        Pair("Configuration already exists", "Конфигурация уже существует");
        Pair("Searching the Steam store…", "Поиск в магазине Steam…");
        Pair("Cancelled.", "Отменено.");
        Pair("Game configured, but updating the overlay failed:", "Игра настроена, но обновить оверлей не удалось:");
        Pair("✓ Game added with warnings (see above). The overlay is now tracking it.", "✓ Игра добавлена с предупреждениями (см. выше). Оверлей уже её отслеживает.");
        Pair("✗ Could not add the game — go back and fix the issue above.", "✗ Не удалось добавить игру — вернитесь и исправьте ошибку выше.");
        Pair("✗ Failed — see the error above.", "✗ Ошибка — смотрите сообщение выше.");
        Pair("Could not add Defender exclusions automatically. Add them manually in Windows Security, or point the Advanced 'GBE release folder' at a pre-extracted GBE release.", "Не удалось добавить исключения Defender автоматически. Добавьте их вручную в «Безопасности Windows» или укажите в дополнительных параметрах папку с уже распакованным выпуском GBE.");
        Pair("Always included", "Всегда включено");
        Pair("Copied to the clipboard.", "Скопировано в буфер.");
        Pair("Saved to {path}", "Сохранено в {path}");
        Pair("Could not save the report:\r\n\r\n", "Не удалось сохранить отчёт:\r\n\r\n");
        Pair("The report could not be built — see overlay.log.", "Не удалось собрать отчёт — смотрите overlay.log.");
        Pair("Left out. The report will record that you chose not to send it, rather than simply not have it.", "Не включено. В отчёте будет записано, что вы решили это не отправлять, а не то, что данных не было.");
        Pair("That file is not there.", "Этого файла нет.");
        Pair("That file could not be read.", "Этот файл не удалось прочитать.");
        Pair("That file is not valid JSON. The report carries the start of it, so what is wrong with it is visible.", "Этот файл — неверный JSON. В отчёте есть его начало, чтобы было видно, что с ним не так.");
        Pair("This game has none.", "У этой игры их нет.");
        Pair("The app version and the build it came from, and the {count} steam_settings folder found for this game.", "Версия программы и сборка, из которой она взята, и {count} папка steam_settings, найденная для этой игры.");
        Pair("The app version and the build it came from, and the {count} steam_settings folders found for this game.", "Версия программы и сборка, из которой она взята, и {count} папок steam_settings, найденных для этой игры.");
        Pair("Your {count} settings as the app reads them, with any API key replaced by {redacted}.", "Ваши настройки ({count}), как их читает программа; ключи API заменены на {redacted}.");
        Pair("The last {sessions} run of the app: {lines} lines, narrowed to this game{removed}.", "Последний запуск программы: {lines} строк, только эта игра{removed}.");
        Pair("The last {sessions} runs of the app: {lines} lines, narrowed to this game{removed}.", "Последние запуски программы ({sessions}): {lines} строк, только эта игра{removed}.");
        Pair(", and {dropped} line about your other games removed", ", и убрана {dropped} строка о других играх");
        Pair(", and {dropped} lines about your other games removed", ", и убрано {dropped} строк о других играх");
        Pair("The game's {count} achievement definitions, where its names, text and icons come from.", "Определения достижений этой игры ({count}): отсюда берутся названия, текст и значки.");
        Pair("The emulator's record of what you have unlocked: {count} entries.", "Запись эмулятора о полученных достижениях: {count} записей.");
    }

    private static string _sharedLanguage = Russian;
    private static readonly System.Threading.AsyncLocal<string?> _scopedLanguage = new();

    /// <summary>
    /// The process language, unless a test has pinned a language on this execution context.
    /// Parallel tests can then switch language without changing what every other test reads.
    /// </summary>
    public static string Language => _scopedLanguage.Value ?? _sharedLanguage;

    public static bool IsRussian => !string.Equals(Language, English, StringComparison.OrdinalIgnoreCase);

    public static void SetLanguage(string? language)
    {
        var value = Normalize(language);
        _sharedLanguage = value;
        _scopedLanguage.Value = value;
    }

    /// <summary>
    /// Pins the UI language for this execution context only. Disposing restores the previous pin,
    /// so a parallel test that never opted in still sees the process default.
    /// </summary>
    internal static IDisposable OverrideLanguage(string? language)
    {
        var previous = _scopedLanguage.Value;
        _scopedLanguage.Value = Normalize(language);
        return new LanguageScope(previous);
    }

    private static string Normalize(string? language) =>
        string.Equals(language, English, StringComparison.OrdinalIgnoreCase) ? English : Russian;

    /// <summary>
    /// The library subtitle: how many games the PC shelf actually has, instead of a number in a tab.
    /// </summary>
    public static string LibraryShelfSummary(int count, bool archive)
    {
        if (!IsRussian)
            return (archive ? "In archive: " : "Installed on PC: ") + count + (count == 1 ? " game" : " games");

        var lastTwo = count % 100;
        var last = count % 10;
        var word = lastTwo is >= 11 and <= 14
            ? "игр"
            : last switch
            {
                1 => "игра",
                2 or 3 or 4 => "игры",
                _ => "игр"
            };
        return (archive ? "В архиве " : "Установлено на ПК ") + count + " " + word;
    }

    private sealed class LanguageScope : IDisposable
    {
        private readonly string? _previous;
        private bool _disposed;

        public LanguageScope(string? previous) => _previous = previous;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;
            _scopedLanguage.Value = _previous;
        }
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

    public static string ConnoisseurDescription() => T("Install and configure Achievement Overlay");

    public static readonly DependencyProperty OriginalsProperty = DependencyProperty.RegisterAttached(
        "Originals", typeof(Dictionary<DependencyProperty, string>), typeof(UiText));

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

            // A plain TextBlock stores its words in Text. Writing that property replaces the
            // implicit Run, so the walk must not then visit the collection it just rebuilt.
            // A Hyperlink or Span stays put, and the Runs inside it are translated instead.
            var skipLogical = false;
            if (node is TextBlock block && ContainsOnlyRuns(block))
            {
                Assign(block, TextBlock.TextProperty, block.Text);
                skipLogical = true;
            }

            Translate(node);
            if (!skipLogical)
            {
                var logicalChildren = new List<DependencyObject>();
                foreach (var child in LogicalTreeHelper.GetChildren(node))
                {
                    if (child is DependencyObject logical)
                        logicalChildren.Add(logical);
                }

                foreach (var logical in logicalChildren)
                    Walk(logical);
            }

            // A TextBlock's logical children are Runs, Hyperlinks and Spans. Those are content
            // elements, not visuals, and GetChildrenCount throws on them.
            if (node is Visual or System.Windows.Media.Media3D.Visual3D)
            {
                var count = VisualTreeHelper.GetChildrenCount(node);
                for (var i = 0; i < count; i++)
                    Walk(VisualTreeHelper.GetChild(node, i));
            }
        }

        Walk(root);
    }

    private static bool ContainsOnlyRuns(TextBlock block)
    {
        foreach (Inline inline in block.Inlines)
        {
            if (inline is not Run)
                return false;
        }

        return true;
    }

    private static void Translate(DependencyObject node)
    {
        // Run carries the words. Hyperlink and Span only group child Runs, so they have nothing
        // of their own to translate, and none of the three is a visual.
        if (node is Run run)
        {
            Assign(run, Run.TextProperty, run.Text);
            return;
        }

        if (node is not (Visual or System.Windows.Media.Media3D.Visual3D))
            return;

        if (node is Window window)
            Assign(window, Window.TitleProperty, window.Title);
        // TextBlock.Text is the joined text of its Runs. Writing it clears the inlines, which drops
        // a Hyperlink and invalidates the walk, so the Runs are translated and the property is not.
        if (node is HeaderedContentControl header && header.Header is string headerText)
            Assign(header, HeaderedContentControl.HeaderProperty, headerText);
        if (node is ContentControl content && content.Content is string contentText)
            Assign(content, ContentControl.ContentProperty, contentText);
        if (node is FrameworkElement element && element.ToolTip is string tip)
            Assign(element, FrameworkElement.ToolTipProperty, tip);
        var automationName = AutomationProperties.GetName(node);
        if (!string.IsNullOrEmpty(automationName))
            Assign(node, AutomationProperties.NameProperty, automationName);
    }

    private static void Assign(DependencyObject target, DependencyProperty property, string current)
    {
        if (target.GetValue(OriginalsProperty) is not Dictionary<DependencyProperty, string> originals)
        {
            originals = new Dictionary<DependencyProperty, string>();
            target.SetValue(OriginalsProperty, originals);
        }

        if (!originals.TryGetValue(property, out var original))
        {
            if (string.IsNullOrEmpty(current))
                return;
            originals[property] = current;
            original = current;
        }

        var translated = T(original);
        if (!string.Equals(current, translated, StringComparison.Ordinal))
            target.SetValue(property, translated);
    }
}
