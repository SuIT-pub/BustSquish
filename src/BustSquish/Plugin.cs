using BepInEx;
using BepInEx.Logging;
using BustSquish.Unity;
using KKAPI;
using KKAPI.Chara;

namespace BustSquish
{
    [BepInPlugin(GUID, PluginName, Version)]
    [BepInProcess("StudioNEOV2")]
    [BepInDependency(KoikatuAPI.GUID)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string GUID = "com.suitithub.bustsquish";
#if PLUS
        public const string PluginName = "BustSquish Plus";
        public const string Edition = "Plus";
#else
        public const string PluginName = "BustSquish";
        public const string Edition = "Free";
#endif
        public const string Version = "0.2.0";

        public static Plugin Instance { get; private set; } = null!;
        public static ManualLogSource Log { get; private set; } = null!;
        internal static Settings Cfg { get; private set; } = null!;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Cfg = new Settings(Config);
            CharacterApi.RegisterExtraBehaviour<SquishController>(GUID);
            HarmonyLib.Harmony.CreateAndPatchAll(typeof(Unity.BreastForce.StepPatch), GUID);
            gameObject.AddComponent<SquishScheduler>();
            gameObject.AddComponent<BreastRootsDriver>();
            gameObject.AddComponent<DebugDraw>();
            StudioUi.Register();
            SettingsWindow.Register(this);
#if PLUS
            BustSquish.Plus.ClothingTab.Register();
#endif
            gameObject.AddComponent<DevJob>();
            DevCommands.Register();
            Hooks.Apply();
            ChestPosing.Apply();
        }
    }
}
