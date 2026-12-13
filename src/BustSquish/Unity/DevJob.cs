using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BustSquish.Unity
{
    /// <summary>Developer automation, inert unless <c>BepInEx/config/BustSquish.devjob.txt</c> appears. Polled every
    /// second while Studio runs: each line runs in order (one per frame, <c>wait</c> pauses), its result is appended
    /// to <c>BustSquish.devjob.txt.log</c>, the job file is deleted and <c>-- done</c> closes the batch.
    /// Built-ins: <c>wait &lt;s&gt;</c>, <c>quit</c> (answers Studio's exit confirmation as well).</summary>
    internal sealed class DevJob : MonoBehaviour
    {
        public static readonly Dictionary<string, Func<string, string>> Handlers =
            new Dictionary<string, Func<string, string>>(StringComparer.OrdinalIgnoreCase);

        private static string JobPath => Path.Combine(Paths.ConfigPath, "BustSquish.devjob.txt");
        private static string LogPath => JobPath + ".log";

        private readonly Queue<string> _lines = new Queue<string>();
        private float _nextPoll;
        private float _waitUntil;
        private float _quitAgainAt = -1f;

        public static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        /// <summary>Dev: called every frame after the game's animation and physics.</summary>
        public static System.Action? PerFrame;
        private void LateUpdate() { PerFrame?.Invoke(); }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (_quitAgainAt > 0f && now >= _quitAgainAt)
            {
                // Studio answers the first quit with its StudioExit confirmation scene; a second quit while that
                // scene is loaded goes through.
                Plugin.Log.LogInfo("DevJob: confirming exit (StudioExit loaded: " + SceneManager.GetSceneByName("StudioExit").isLoaded + ")");
                _quitAgainAt = now + 3f;
                Application.Quit();
                return;
            }
            if (_lines.Count == 0)
            {
                if (now < _nextPoll) return;
                _nextPoll = now + 1f;
                if (!File.Exists(JobPath)) return;
                try
                {
                    foreach (var l in File.ReadAllLines(JobPath))
                        if (l.Trim().Length > 0) _lines.Enqueue(l.Trim());
                    File.Delete(JobPath);
                }
                catch (IOException) { _lines.Clear(); return; } // still being written; next poll
                _lines.Enqueue("--done");
                return;
            }
            if (now < _waitUntil) return;

            string line = _lines.Dequeue();
            if (line == "--done") { Append("-- done"); return; }
            int sp = line.IndexOf(' ');
            string cmd = sp < 0 ? line : line.Substring(0, sp);
            string arg = sp < 0 ? "" : line.Substring(sp + 1).Trim();
            string result;
            try
            {
                switch (cmd.ToLowerInvariant())
                {
                    case "wait":
                        _waitUntil = now + F(arg);
                        result = "ok";
                        break;
                    case "quit":
                        Append(line + " -> quitting");
                        Append("-- done");
                        _lines.Clear();
                        _quitAgainAt = now + 3f;
                        Application.Quit();
                        return;
                    default:
                        result = Handlers.TryGetValue(cmd, out var h) ? h(arg) : "unknown command";
                        break;
                }
            }
            catch (Exception e)
            {
                result = "ERROR " + e;
            }
            Append(line + " -> " + result);
        }

        private static void Append(string text)
        {
            try { File.AppendAllText(LogPath, text + Environment.NewLine); }
            catch (Exception e) { Plugin.Log.LogWarning("DevJob log: " + e.Message); }
        }
    }
}
