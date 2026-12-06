using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace CreatorUnlock
{
    [BepInPlugin(Guid, "CreatorUnlock", "1.0.0")]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "vision009crash.creatorunlock";

        public static ManualLogSource Log;
        public static ConfigEntry<bool> Enabled;
        public static ConfigEntry<bool> NewProfileOnly;
        public static ConfigEntry<bool> IncludeClothes;
        public static ConfigEntry<bool> ShowLoadingText;

        private void Awake()
        {
            Log = Logger;

            Enabled = Config.Bind("General", "Enabled", true,
                "Add hidden and chest-only items to the avatar customization menu.");
            NewProfileOnly = Config.Bind("General", "NewProfileOnly", true,
                "Only add the extra items while creating a new character. " +
                "Turn off to also see them in the journal's avatar customization.");
            IncludeClothes = Config.Bind("General", "IncludeClothes", true,
                "Also add hidden clothes (tops, legs, boots, hats...) to the clothes tab, not only hair, faces, face paint and scars.");
            ShowLoadingText = Config.Bind("General", "ShowLoadingText", true,
                "Show a small 'Loading hidden items' line while the item list is being downloaded.");

            new Harmony(Guid).PatchAll(typeof(MenuPatch));

            GameObject go = new GameObject("_CreatorUnlock");
            go.AddComponent<Catalog>();
            DontDestroyOnLoad(go);

            Log.LogInfo("CreatorUnlock loaded");
        }
    }
}
