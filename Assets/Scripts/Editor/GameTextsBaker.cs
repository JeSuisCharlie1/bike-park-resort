using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.Localization.Tables;

namespace BikeParkResort.Editor
{
    /// <summary>
    /// Writes every text the game shows, in each of its languages, into the localization
    /// tables the interface reads. The texts live here: change them here and bake again,
    /// since baking overwrites what the tables hold and drops the keys no longer listed.
    /// </summary>
    public static class GameTextsBaker
    {
        /// <summary>The table the interface's texts are in. Layouts name it in their bindings.</summary>
        public const string Table = "UI";

        const string Root = "Assets/Localization";
        const string SettingsPath = Root + "/Localization Settings.asset";
        const string English = "en";
        const string French = "fr";

        // The key a layout binds to, then the text in English and in French.
        static readonly (string Key, string English, string French)[] Texts =
        {
            ("newGame.title", "New game", "Nouvelle partie"),
            ("newGame.hint", "Choose your mountain before you open the resort.", "Choisissez votre montagne avant d'ouvrir la station."),
            ("newGame.summits", "Summits", "Sommets"),
            ("newGame.relief", "Relief", "Relief"),
            ("newGame.forest", "Forest", "Forêt"),
            ("newGame.water", "Water", "Eau"),
            ("newGame.water.none", "None", "Aucune"),
            ("newGame.water.lake", "Lake", "Lac"),
            ("newGame.water.lakeAndStream", "Lake and stream", "Lac et torrent"),
            ("newGame.seed", "Seed", "Graine"),
            ("newGame.newMap", "New map", "Nouvelle carte"),
            ("newGame.unplayable", "This seed gives no mountain to play on with these settings. Try another one.", "Cette graine ne donne pas de montagne jouable avec ces réglages. Essayez-en une autre."),
            ("newGame.start", "Start", "Commencer"),
            ("build.trails", "Trails", "Pistes"),
            ("build.trails.hint", "Click: build on to a new point  ·  Enter, Esc or double click: finish the trail  ·  Backspace: take the last point back",
                "Clic : construire jusqu'à un nouveau jalon  ·  Entrée, Échap ou double-clic : terminer la piste  ·  Retour arrière : reprendre le dernier jalon"),
        };

        [MenuItem("Bike Park Resort/Bake Game Texts")]
        public static void Bake()
        {
            Directory.CreateDirectory(Root);
            UseSettings();
            Locale english = Language(English);
            Locale french = Language(French);

            StringTableCollection collection = LocalizationEditorSettings.GetStringTableCollection(Table)
                ?? LocalizationEditorSettings.CreateStringTableCollection(Table, Root, new List<Locale> { english, french });
            StringTable inEnglish = TableIn(collection, english);
            StringTable inFrench = TableIn(collection, french);

            foreach ((string key, string englishText, string frenchText) in Texts)
            {
                inEnglish.AddEntry(key, englishText);
                inFrench.AddEntry(key, frenchText);
            }

            var listed = new HashSet<string>(Texts.Select(text => text.Key));
            foreach (string dropped in collection.SharedData.Entries.Select(entry => entry.Key).Where(key => !listed.Contains(key)).ToList())
            {
                collection.RemoveEntry(dropped);
            }

            EditorUtility.SetDirty(collection);
            EditorUtility.SetDirty(collection.SharedData);
            EditorUtility.SetDirty(inEnglish);
            EditorUtility.SetDirty(inFrench);
            LocalizationEditorSettings.EditorEvents.RaiseCollectionModified(null, collection);
            AssetDatabase.SaveAssets();
        }

        /// <summary>The project's localization settings, made on the first bake.</summary>
        static void UseSettings()
        {
            if (LocalizationEditorSettings.ActiveLocalizationSettings != null) return;

            var settings = AssetDatabase.LoadAssetAtPath<LocalizationSettings>(SettingsPath);
            if (settings == null)
            {
                // A new one starts in the player's own language when the game has it, in English otherwise.
                settings = ScriptableObject.CreateInstance<LocalizationSettings>();
                settings.name = "Localization Settings";
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }

            LocalizationEditorSettings.ActiveLocalizationSettings = settings;
        }

        static Locale Language(string code)
        {
            Locale locale = LocalizationEditorSettings.GetLocale(code);
            if (locale != null) return locale;

            locale = Locale.CreateLocale(code);
            AssetDatabase.CreateAsset(locale, $"{Root}/{locale.LocaleName}.asset");
            LocalizationEditorSettings.AddLocale(locale);
            return locale;
        }

        static StringTable TableIn(StringTableCollection collection, Locale locale)
        {
            return (StringTable)(collection.GetTable(locale.Identifier) ?? collection.AddNewTable(locale.Identifier));
        }
    }
}
