using BeatSaberMarkupLanguage.GameplaySetup;
using HarmonyLib;
using IPA;
using IPA.Config.Stores;
using MixedRealityPortals.UI;
using SiraUtil.Zenject;
using System;
using System.Diagnostics;
using UnityEngine;
using Zenject;
using IPAConfig = IPA.Config.Config;
using IPALogger = IPA.Logging.Logger;

namespace MixedRealityPortals
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    public class Plugin
    {
        internal static Plugin Instance { get; private set; }
        internal static IPALogger Log { get; private set; }
        internal static bool LegacyPortalsActive { get; private set; }

        [Init]
        public void Init(IPALogger logger, [IPAConfig.NameAttribute("MixedRealityPortals")] IPAConfig conf, Zenjector zenjector)
        {
            Instance = this;
            Log = logger;
            Config.Instance = conf.Generated<Config>();
            Log.Info("Mixed Reality Portals initialized.");

            // The settings tab only needs the menu installer. The scene controller persists across songs.
            zenjector.Install<MenuInstaller>(Location.Menu);
        }

        [OnStart]
        public void OnApplicationStart()
        {
            CheckLegacyPortals();
            if (LegacyPortalsActive)
            {
                Log.Warn("AutoBS mixed reality is active. Disable its menu and gameplay portals and restart to use Mixed Reality Portals.");
                return;
            }

            // OpenXR Feature Manager registers features once, before the first song is selected.
            var config = Config.Instance;
            if (config.EnablePlugin &&
                (config.EnableMixedRealityMenus || config.EnableMixedRealityStandard || config.EnableMixedReality360))
                MixedRealityNativePassthrough.Register();

            var harmony = new Harmony("com.procedure1.MixedRealityPortals");
            harmony.PatchAll();
            EnvironmentVisualsBootstrap.Create();
        }

        // While both mods ship portals, only one should change camera masks or submit an underlay.
        // Inspect the loaded plugin once. No AutoBS assembly reference or access to its config file.
        private static void CheckLegacyPortals()
        {
            var assembly = IPA.Loader.PluginManager.GetPluginFromId("AutoBS")?.Assembly;
            var type = assembly?.GetType("AutoBS.Config");
            var settings = type?.GetProperty("Instance")?.GetValue(null);
            if (settings == null) return;

            bool Enabled(string property) => type.GetProperty(property)?.GetValue(settings) is true;
            if (!Enabled("EnablePlugin")) return;

            LegacyPortalsActive = Enabled("EnableMixedRealityStandard") || Enabled("EnableMixedReality360") ||
                                  Enabled("EnableMixedRealityMenus");
        }

        internal static class EnvironmentVisualsBootstrap
        {
            internal static void Create()
            {
                if (UnityEngine.Object.FindAnyObjectByType<MixedRealityController>() != null)
                    return;

                var go = new GameObject("MixedRealityPortals_EnvironmentVisualsManager");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<MixedRealityController>();
                LogDebug("Created persistent EnvironmentVisualsManager");
            }
        }

        [Conditional("DEBUG")]
        public static void LogDebug(string message) => Log.Info($"[DEBUG] {message}");
    }

    public class MenuInstaller : Installer
    {
        public override void InstallBindings()
        {
            Container.BindInterfacesAndSelfTo<GameplaySetupTabRegister>().AsSingle();
        }
    }

    public class GameplaySetupTabRegister : IInitializable, IDisposable
    {
        private const string TabName = "MR Portals";
        private const string ResourcePath = "MixedRealityPortals.UI.GameplaySetupView.bsml";
        private readonly GameplaySetupView _view = new GameplaySetupView();

        public void Initialize()
        {
            GameplaySetup.Instance.AddTab(TabName, ResourcePath, _view);
            MixedRealityController.PassthroughChanged += _view.RefreshPassthroughStatus;
        }

        public void Dispose()
        {
            MixedRealityController.PassthroughChanged -= _view.RefreshPassthroughStatus;
            GameplaySetup.Instance?.RemoveTab(TabName);
        }
    }
}
