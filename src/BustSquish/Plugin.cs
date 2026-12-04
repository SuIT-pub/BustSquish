using BepInEx;
using BepInEx.Logging;
using BustSquish.Unity;
using KKAPI;

namespace BustSquish
{
    [BepInPlugin(GUID, PluginName, Version)]
    [BepInProcess("StudioNEOV2")]
    [BepInDependency(KoikatuAPI.GUID)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string GUID = "com.suitithub.bustsquish";
        public const string PluginName = "BustSquish";
        public const string Version = "0.1.0";

        public static Plugin Instance { get; private set; } = null!;
        public static ManualLogSource Log { get; private set; } = null!;

        private void Awake()
        {
            Instance = this;
            Log = Logger;
            gameObject.AddComponent<DevJob>();
            SpikeCommands.Register(gameObject);
        }
    }
}
