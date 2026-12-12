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
        public const string PluginName = "BustSquish";
        public const string Version = "0.2.2";

        public static Plugin Instance { get; private set; } = null!;
        public static ManualLogSource Log { get; private set; } = null!;
        internal static Settings Cfg { get; private set; } = null!;
        /// <summary>Frame of the last Studio scene load or import (-100: none).</summary>
        internal static int LastSceneLoadFrame = -100;
        /// <summary>Real time of the last scene load or import (see <see cref="Core.LoadSettle"/>).</summary>
        internal static float LastSceneLoadTime = -1000f;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            Cfg = new Settings(Config);
            Cfg.LoadPresets();
            // Characters reloaded right after a scene load or import came with the scene (see SquishController.OnReload).
            if (KKAPI.Studio.StudioAPI.InsideStudio)
                KKAPI.Studio.SaveLoad.StudioSaveLoadApi.SceneLoad += (_, e) =>
                {
                    if (e.Operation != KKAPI.Studio.SaveLoad.SceneOperationKind.Clear) { LastSceneLoadFrame = UnityEngine.Time.frameCount; LastSceneLoadTime = UnityEngine.Time.realtimeSinceStartup; }
                };
            CharacterApi.RegisterExtraBehaviour<SquishController>(GUID);
            HarmonyLib.Harmony.CreateAndPatchAll(typeof(Unity.BreastForce.StepPatch), GUID);
            gameObject.AddComponent<SquishScheduler>();
            gameObject.AddComponent<BreastRootsDriver>();
            gameObject.AddComponent<DebugDraw>();
            StudioUi.Register();
            SettingsWindow.Register(this);
            BustSquish.Clothing.ClothingTab.Register();
#if DEVTOOLS
            gameObject.AddComponent<DevJob>();
            DevCommands.Register();
#endif
            Hooks.Apply();
            ChestPosing.Apply();
        }
    }
}
