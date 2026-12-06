using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BustSquish.Unity
{
    /// <summary>Dev helpers for recordings and pose hunting:
    /// timescale &lt;x&gt; ; posescan &lt;folder&gt; | &lt;settleSeconds&gt; | &lt;outFile&gt;</summary>
    internal sealed class DevMorph : MonoBehaviour
    {
        private static DevMorph? _scan;

        public static void Register()
        {
            DevJob.Handlers["timescale"] = a => { Time.timeScale = DevJob.F(a); return "timeScale " + Time.timeScale; };
            DevJob.Handlers["posescan"] = a =>
            {
                var p = a.Split('|').Select(x => x.Trim()).ToArray();
                if (p.Length < 3) return "usage: posescan folder | settleSeconds | outFile";
                var c = SquishController.All.FirstOrDefault();
                var oci = c != null ? KKAPI.Studio.StudioObjectExtensions.GetOCIChar(c.ChaControl) : null;
                if (c == null || oci == null) return "no female character";
                Stop();
                var files = System.IO.Directory.GetFiles(System.IO.Path.Combine(UserData.Path, "studio/pose/" + p[0]), "*.png", System.IO.SearchOption.AllDirectories);
                System.Array.Sort(files);
                _scan = new GameObject("BustSquish.DevScan").AddComponent<DevMorph>();
                _scan.StartCoroutine(Scan(oci, c, files, DevJob.F(p[1]), p[2]));
                return "scanning " + files.Length;
            };
        }

        /// <summary>Loads every pose under a folder, lets it settle, and writes how much it presses the breasts:
        /// pressed skin points, deepest press, give-way. To find poses that show the plugin off.</summary>
        private static System.Collections.IEnumerator Scan(Studio.OCIChar oci, SquishController c, string[] files, float settle, string outFile)
        {
            var lines = new List<string>();
            foreach (var f in files)
            {
                Studio.PauseCtrl.Load(oci, f);
                float t0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t0 < settle) yield return null;
                var o = c.CurrentOffsets; var n = c.LastNormals;
                int inN = 0; float deep = 0f;
                for (int i = 0; i < o.Length && i < n.Length; i++)
                {
                    float d = -Vector3.Dot(o[i], n[i]);
                    if (d > 0.005f) { inN++; deep = Mathf.Max(deep, d); }
                }
                float turn = (c.Move.Turn(0).magnitude + c.Move.Turn(1).magnitude) * Mathf.Rad2Deg;
                float slide = (c.Move.Slide(0).magnitude + c.Move.Slide(1).magnitude) * 100f;
                lines.Add($"{inN}\t{deep * 100f:F0}\t{turn:F1}\t{slide:F0}\t{f}");
                System.IO.File.WriteAllLines(outFile, lines.ToArray());
            }
            lines.Add("done");
            System.IO.File.WriteAllLines(outFile, lines.ToArray());
        }

        private static void Stop()
        {
            if (_scan != null) { _scan.StopAllCoroutines(); Destroy(_scan.gameObject); _scan = null; }
        }
    }
}
