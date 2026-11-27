using System;
using System.Collections.Generic;
using UnityEngine;

namespace RogueMinimap
{
    internal static class Log
    {
        private const string Prefix = "[RogueMinimap] ";

        // Errors raised inside per-frame code are throttled per call site so a bad frame
        // can't flood Player.log with thousands of identical stack traces.
        private static readonly Dictionary<string, float> LastErrorTime = new Dictionary<string, float>();
        private const float ErrorCooldown = 10f;

        public static void Info(string message) => Debug.Log(Prefix + message);

        public static void Warn(string message) => Debug.LogWarning(Prefix + message);

        public static void Error(string site, Exception e)
        {
            float now = Time.realtimeSinceStartup;
            if (LastErrorTime.TryGetValue(site, out float last) && now - last < ErrorCooldown)
            {
                return;
            }
            LastErrorTime[site] = now;
            Debug.LogError(Prefix + site + " failed: " + e);
        }
    }
}
