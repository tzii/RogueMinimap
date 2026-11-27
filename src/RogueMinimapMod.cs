using System;
using ModGenesia;

namespace RogueMinimap
{
    /// <summary>
    /// Entry point found by the game's ModGenesia loader (it instantiates the first
    /// class deriving from RogueGenesiaMod in each mod DLL).
    /// </summary>
    public class RogueMinimapMod : RogueGenesiaMod
    {
        public const string Version = "1.1.0";

        public override void OnModLoaded(ModData modData)
        {
            Log.Info("Loaded v" + Version + ".");
            try
            {
                MinimapRuntime.Ensure();
            }
            catch (Exception e)
            {
                Log.Error("OnModLoaded", e);
            }
        }

        public override void OnRegisterModdedContent()
        {
            // The loader clears modded options and keybinds before every (re)activation,
            // so registering here each time is correct and never duplicates entries.
            try
            {
                MinimapSettings.Register();
                MinimapInput.Register();
            }
            catch (Exception e)
            {
                Log.Error("OnRegisterModdedContent", e);
            }
        }

        public override void OnAllContentLoaded()
        {
            try
            {
                MinimapSettings.EnsureDefaults();
            }
            catch (Exception e)
            {
                Log.Error("OnAllContentLoaded", e);
            }
        }
    }
}
