using IPA;
using IPA.Config;
using IPA.Config.Stores;
using PlayFirst.Installers;
using SiraUtil.Zenject;
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace PlayFirst
{
    [Plugin(RuntimeOptions.SingleStartInit)]
    public sealed class Plugin
    {
        internal static bool disable_run = false;
        internal static bool confirmed = false;
        private static GameObject submitlater;
        private static AudioTimeSyncController sd_audiocontroller;


        private static readonly Lazy<PropertyInfo> beatleader_replay = new Lazy<PropertyInfo>(() => FindFlag("BeatLeader.Replayer.ReplayerLauncher, BeatLeader", "IsStartedAsReplay"));
        private static readonly Lazy<PropertyInfo> scoresaber_replay = new Lazy<PropertyInfo>(() => FindFlag("ScoreSaber.Features.Replays.ReplayStateRegistry, ScoreSaber", "IsPlaybackEnabled"));

        // There's no score to decide about in practice mode and replays, and multiplayer can't be paused
        internal static bool CanDecide =>
            BS_Utils.Plugin.LevelData.Mode != BS_Utils.Gameplay.Mode.Multiplayer &&
            BS_Utils.Plugin.LevelData.GameplayCoreSceneSetupData?.practiceSettings == null &&
            !(beatleader_replay.Value?.GetValue(null) is true) &&
            !(scoresaber_replay.Value?.GetValue(null) is true);

        private static PropertyInfo FindFlag(string type, string property) =>
            Type.GetType(type, false)?.GetProperty(property, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        [Init]
        public void Init(IPA.Logging.Logger logger, Config conf, Zenjector zenjector)
        {
            Logger.log = logger;
            PluginConfig.Instance = conf.Generated<PluginConfig>();

            zenjector.Install<PlayFirstMenuInstaller>(Location.Menu);
        }

        [OnStart]
        public void OnApplicationStart()
        {
            BS_Utils.Utilities.BSEvents.gameSceneLoaded += BSEvents_gameSceneLoaded;
            BS_Utils.Utilities.BSEvents.energyReachedZero += BSEvents_energyReachedZero;
            BS_Utils.Utilities.BSEvents.menuSceneLoaded += BSEvents_menuSceneLoaded;
            BS_Utils.Utilities.BSEvents.LevelFinished += BSEvents_LevelFinished;

            // Notes: Creating this here crashes BS Utils and causes other errors
            //submitlater = new GameObject("SubmitLater");
            //submitlater.AddComponent<SubmitLater>();
            //GameObject.DontDestroyOnLoad(submitlater);

            Donate.Refresh_Text();
        }

        // Destroy GameObject when back to menu so it's not running every frame of the menu
        private void BSEvents_menuSceneLoaded() // Check if pause menu counts as menuscene loaded
        {
            //Logger.log.Debug("In Menu");

            if (submitlater != null)
            {
                GameObject.Destroy(submitlater);
                //Logger.log.Debug("Game Object Destroyed");
            }
        }

        // The song keeps playing for a moment after quitting, the finished level must not be paused anymore
        private void BSEvents_LevelFinished(object sender, BS_Utils.Utilities.LevelFinishedEventArgs args)
        {
            if (submitlater != null)
            {
                submitlater.SetActive(false); // Destroy only takes effect at the end of the frame
                GameObject.Destroy(submitlater);
            }
        }

        private void BSEvents_gameSceneLoaded()
        {
            //Logger.log.Debug("In Map");

            // Pause Menu state. Always set to false at start of any map.
            disable_run = false;
            confirmed = false;

            if (PluginConfig.Instance.always_show_on_pause && CanDecide)
            {
                CancelButtonViewController.Instance.ShowButton();
            }

            // Allowed for all modes: Standard, Party, MP, Campaign
            if (PluginConfig.Instance.disableallscores_enabled) 
            {
                BS_Utils.Gameplay.ScoreSubmission.DisableSubmission("All Scores");
                disable_run = true; // Pause Menu state
                confirmed = true;

                Logger.log.Debug("All scores disabled");
                return;
            }

            // Allowed for Solo and MP only
            // Disable for Campaign: Probably annoying if user habitually leaves this toggled on
            if (PluginConfig.Instance.songduration_enabled && 
               (BS_Utils.Plugin.LevelData.Mode == BS_Utils.Gameplay.Mode.Standard || BS_Utils.Plugin.LevelData.Mode == BS_Utils.Gameplay.Mode.Multiplayer))
            {
                sd_audiocontroller = Resources.FindObjectsOfTypeAll<AudioTimeSyncController>().LastOrDefault();

                if (sd_audiocontroller != null && sd_audiocontroller.songEndTime <= PluginConfig.Instance.songduration_threshold)
                {
                    BS_Utils.Gameplay.ScoreSubmission.DisableSubmission("Song Duration");
                    disable_run = true; // Pause Menu state
                    confirmed = true;

                    Logger.log.Debug("Score disabled by Song Duration");
                    return;
                }
            }

            // Allow only for Standard
            // Disable for MP: Unsure about pausing behaviour in MP
            // Disable for Campaign: Probably annoying if user habitually leaves this toggled on
            // Disable for Party: Probably no use case
            // Disable for practice and replays: Scores are never submitted
            // If all score disabled, don't bother with this :)
            if (PluginConfig.Instance.submitlater_enabled && CanDecide && BS_Utils.Plugin.LevelData.Mode == BS_Utils.Gameplay.Mode.Standard)
            {
                //Logger.log.Debug("Submit Later enabled");

                submitlater = new GameObject("SubmitLater");
                submitlater.AddComponent<SubmitLater>();
                GameObject.DontDestroyOnLoad(submitlater);

                Logger.log.Debug("SubmitLater enabled");
            }
            //Logger.log.Debug("End GameSceneLoaded");
        }

        private void BSEvents_energyReachedZero()
        {
            //Logger.log.Debug("Map Failed");

            // Allow for: Standard, Party, MP
            // Disable for Campaign: Some missions might have NF as a modifier
            // No need to check if NF is on: Same as just disabling submission whenever player fails LOL
            if (PluginConfig.Instance.betternofail_enabled && BS_Utils.Plugin.LevelData.Mode != BS_Utils.Gameplay.Mode.Mission)
            {
                BS_Utils.Gameplay.ScoreSubmission.DisableSubmission("Better NoFail");
                disable_run = true; // Pause Menu state
                confirmed = true;
                
                Logger.log.Debug("Score disabled by Better NoFail");
            }
        }

        [OnExit]
        public void OnApplicationQuit()
        {
            BS_Utils.Utilities.BSEvents.gameSceneLoaded -= BSEvents_gameSceneLoaded;
            BS_Utils.Utilities.BSEvents.energyReachedZero -= BSEvents_energyReachedZero;
            BS_Utils.Utilities.BSEvents.menuSceneLoaded -= BSEvents_menuSceneLoaded;
            BS_Utils.Utilities.BSEvents.LevelFinished -= BSEvents_LevelFinished;

            if (submitlater != null)
            {
                GameObject.Destroy(submitlater);
            }
        }
    }
}