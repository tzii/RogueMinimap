using ModGenesia;
using RogueGenesia.Data;
using UnityEngine.InputSystem;

namespace RogueMinimap
{
    /// <summary>
    /// Keybinds registered with the game, so they show up (and can be rebound) in the
    /// game's Controls menu. Falls back to the default keys if registration failed.
    /// </summary>
    internal static class MinimapInput
    {
        private const string Category = "Minimap";

        private static KeyBindScriptableObject s_toggle;
        private static KeyBindScriptableObject s_bigMap;
        private static KeyBindScriptableObject s_zoomIn;
        private static KeyBindScriptableObject s_zoomOut;

        public static void Register()
        {
            // New action names (v1.1 swapped the default keys), so an old saved binding
            // for the previous names can't put both actions on the same key.
            s_bigMap = Add("Open map", "RogueMinimap_Map", "m");
            s_toggle = Add("Toggle minimap", "RogueMinimap_ToggleMini", "n");
            s_zoomIn = Add("Minimap zoom in", "RogueMinimap_ZoomIn", "equals");
            s_zoomOut = Add("Minimap zoom out", "RogueMinimap_ZoomOut", "minus");
        }

        private static KeyBindScriptableObject Add(string displayName, string actionName, string key)
        {
            KeyBindScriptableObject keybind = ModOption.MakeKeyBindFromKey(displayName, actionName, key, Category);
            if (keybind == null)
            {
                return null;
            }
            keybind.name = actionName;
            return ModOption.AddKeybind(keybind);
        }

        public static bool TogglePressed => Pressed(s_toggle, Key.N);

        public static bool BigMapPressed => Pressed(s_bigMap, Key.M);

        public static bool ZoomInPressed => Pressed(s_zoomIn, Key.Equals) || FallbackPressed(Key.NumpadPlus);

        public static bool ZoomOutPressed => Pressed(s_zoomOut, Key.Minus) || FallbackPressed(Key.NumpadMinus);

        private static bool Pressed(KeyBindScriptableObject keybind, Key fallback)
        {
            // Unity's overloaded == treats destroyed ScriptableObjects as null.
            if (keybind != null && keybind.Action != null)
            {
                InputAction action = keybind.Action;
                if (!action.enabled)
                {
                    action.Enable();
                }
                return action.WasPressedThisFrame();
            }
            return FallbackPressed(fallback);
        }

        private static bool FallbackPressed(Key key)
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard[key].wasPressedThisFrame;
        }
    }
}
