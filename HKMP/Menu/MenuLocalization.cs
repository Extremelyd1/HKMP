// Part of the HKMP Steam P2P fork (2026-12), licensed under LGPL-2.1 like HKMP. See FORK_CHANGES.md.
using System.Collections.Generic;

namespace Hkmp.Menu;

/// <summary>
/// Russian translations of the HKMP settings menus, used when the game language is Russian.
/// </summary>
internal static class MenuLocalization {
    private static readonly Dictionary<string, string> Russian = new() {
        // Main menu
        ["Client Settings"] = "Настройки клиента",
        ["Menu for changing the settings of the client"] = "Меню настроек клиента",
        ["Server Settings"] = "Настройки сервера",
        ["Menu for changing the settings of the server for authorized players"] =
            "Меню настроек сервера для авторизованных игроков",
        ["HKMP Client Settings"] = "HKMP: настройки клиента",
        ["HKMP Server Settings"] = "HKMP: настройки сервера",
        ["Off"] = "Выкл",
        ["On"] = "Вкл",

        // Client settings
        ["Team"] = "Команда",
        ["Skin"] = "Скин",
        ["Full Synchronisation"] = "Полная синхронизация",
        ["Synchronise enemies, bosses, world changes, and saves in multiplayer games"] =
            "Синхронизировать врагов, боссов, изменения мира и сохранения в сетевой игре",
        ["Ping Display"] = "Показывать пинг",
        ["HUD element that shows the player's ping in multiplayer games"] =
            "Элемент интерфейса с пингом в сетевой игре",
        ["Key to open the chat"] = "Клавиша чата",
        ["Select one of several teams"] = "Выберите одну из команд",
        ["Team selection is currently disabled"] = "Выбор команды сейчас отключён",
        ["Select a skin"] = "Выберите скин",
        ["Skin selection is currently disabled"] = "Выбор скина сейчас отключён",

        // Server settings: co-op
        ["Enemy Scaling"] = "Усиление врагов",
        ["Enemies get tougher with more players in the scene"] =
            "Враги сильнее, когда в комнате больше игроков",
        ["Enemy Scaling Strength"] = "Сила усиления врагов",
        ["Percentage of the scaling, 100 = equal odds with solo play"] =
            "Процент усиления, 100 = шансы как в одиночной игре",
        ["Last Hitter Aggro"] = "Агрессия на последнего",
        ["Enemies target the player that hit them last"] = "Враги атакуют того, кто ударил их последним",
        ["Spectate On Boss Death"] = "Наблюдение после смерти",
        ["Dead players watch the others until the boss or everyone dies"] =
            "Павший в бою с боссом наблюдает за напарником, пока не умрёт босс или все",

        // Server settings: HKMP
        ["PvP"] = "PvP",
        ["Player versus Player damage"] = "Урон игроков друг по другу",
        ["Body Damage"] = "Урон касанием",
        ["If PvP is on, whether player hitboxes do damage"] = "При включённом PvP касание игрока наносит урон",
        ["Global Map Icons"] = "Все игроки на карте",
        ["Always show map icons for all players"] = "Всегда показывать значки всех игроков на карте",
        ["Wayward Compass Map Icons"] = "Значки на карте с компасом",
        ["Only show map icons when Wayward Compass is equipped"] =
            "Показывать значки на карте только с Капризным компасом",
        ["Show Names"] = "Показывать имена",
        ["Show names of player above their characters"] = "Показывать имена над персонажами",
        ["Teams"] = "Команды",
        ["Whether players can join teams"] = "Могут ли игроки вступать в команды",
        ["Skins"] = "Скины",
        ["Whether players can have skins"] = "Могут ли игроки использовать скины",
        ["Parries"] = "Парирование",
        ["Whether parrying certain player attacks is possible"] = "Можно ли парировать атаки игроков",
        ["Nail Damage"] = "Урон гвоздём",
        ["Grubberfly's Elegy Damage"] = "Урон Элегии куколки",
        ["Vengeful Spirit Damage"] = "Урон Мстительного духа",
        ["Shade Soul Damage"] = "Урон Теневой души",
        ["Desolate Dive Damage"] = "Урон Опустошающего пике",
        ["Descending Dark Damage"] = "Урон Нисходящей тьмы",
        ["Howling Wraiths Damage"] = "Урон Воющих духов",
        ["Abyss Shriek Damage"] = "Урон Крика бездны",
        ["Great Slash Damage"] = "Урон Великого удара",
        ["Dash Slash Damage"] = "Урон Удара в рывке",
        ["Cyclone Slash Damage"] = "Урон Ураганного удара",
        ["Spore Shroom Damage"] = "Урон Спорового гриба",
        ["Spore-Dung Shroom Damage"] = "Урон Спорового гриба с Гербом",
        ["Thorns of Agongy Damage"] = "Урон Шипов страданий",
        ["Sharp Shadow Damage"] = "Урон Острой тени",
        ["The number of masks of damage that a player's nail swing deals"] =
            "Сколько масок снимает удар гвоздём",
        ["The number of masks of damage that Grubberfly's Elegy deals"] =
            "Сколько масок снимает Элегия куколки",
        ["The number of masks of damage that Vengeful Spirit deals"] = "Сколько масок снимает Мстительный дух",
        ["The number of masks of damage that Shade Soul deals"] = "Сколько масок снимает Теневая душа",
        ["The number of masks of damage that Desolate Dive deals"] = "Сколько масок снимает Опустошающее пике",
        ["The number of masks of damage that Descending Dark deals"] = "Сколько масок снимает Нисходящая тьма",
        ["The number of masks of damage that Howling Wraiths deals"] = "Сколько масок снимают Воющие духи",
        ["The number of masks of damage that Abyss Shriek deals"] = "Сколько масок снимает Крик бездны",
        ["The number of masks of damage that Great Slash deals"] = "Сколько масок снимает Великий удар",
        ["The number of masks of damage that Dash Slash deals"] = "Сколько масок снимает Удар в рывке",
        ["The number of masks of damage that Cyclone Slash deals"] = "Сколько масок снимает Ураганный удар",
        ["The number of masks of damage that a Spore Shroom cloud deals"] =
            "Сколько масок снимает облако Спорового гриба",
        ["The number of masks of damage that a Spore Shroom cloud with Defender's Crest deals"] =
            "Сколько масок снимает облако Спорового гриба с Гербом защитника",
        ["The number of masks of damage that the Thorns of Agony lash deals"] =
            "Сколько масок снимают Шипы страданий",
        ["The number of masks of damage that a Sharp Shadow dash deals"] = "Сколько масок снимает Острая тень",
    };

    /// <summary>
    /// Whether the game is set to Russian.
    /// </summary>
    private static bool IsRussian {
        get {
            try {
                return global::Language.Language.CurrentLanguage().ToString() == "RU";
            } catch {
                return false;
            }
        }
    }

    /// <summary>
    /// Translate the given English menu text to the game language, if a translation is available.
    /// </summary>
    public static string T(string english) {
        if (english == null || !IsRussian) {
            return english;
        }

        return Russian.TryGetValue(english, out var russian) ? russian : english;
    }
}
