using System;
using System.Reflection;
using UnityEngine;

namespace BustSquish.Clothing
{
    /// <summary>Reads PushUpAI (mikke.pushUpAI) by reflection: whether it has push-up enabled for the character's bra and
    /// top in the outfit now. No hard dependency; without the plugin (or on any surprise) it reads nothing.</summary>
    internal static class PushUpAi
    {
        private static bool _looked;
        private static Type? _controller;
        private static PropertyInfo? _info, _enable;
        private static FieldInfo? _bra, _top;

        private static bool Find()
        {
            if (_looked) return _controller != null;
            _looked = true;
            try
            {
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var t = a.GetType("PushUpAI.PushUpController", false);
                    if (t == null) continue;
                    var info = t.GetProperty("Info", BindingFlags.Public | BindingFlags.Instance);
                    var it = info?.PropertyType;
                    var bra = it?.GetField("Bra", BindingFlags.Public | BindingFlags.Instance);
                    var top = it?.GetField("Top", BindingFlags.Public | BindingFlags.Instance);
                    var enable = bra?.FieldType.GetProperty("EnablePushUp", BindingFlags.Public | BindingFlags.Instance);
                    if (info == null || bra == null || top == null || enable == null) break;
                    _controller = t; _info = info; _bra = bra; _top = top; _enable = enable;
                    break;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("PushUpAI not readable: " + e.Message); _controller = null; }
            return _controller != null;
        }

        /// <summary>The in-memory cloth data (for the dev command that switches it for a test).</summary>
        internal static object? Data(AIChara.ChaControl cha, bool bra)
        {
            if (cha == null || !Find()) return null;
            var c = cha.GetComponent(_controller!);
            var info = c != null ? _info!.GetValue(c, null) : null;
            return info == null ? null : (bra ? _bra! : _top!).GetValue(info);
        }

        internal static PropertyInfo? EnableProperty => Find() ? _enable : null;

        public static bool Read(AIChara.ChaControl cha, out bool bra, out bool top)
        {
            bra = top = false;
            try
            {
                var b = Data(cha, true); var t = Data(cha, false);
                if (b == null && t == null) return false;
                bra = b != null && (bool)_enable!.GetValue(b, null);
                top = t != null && (bool)_enable!.GetValue(t, null);
                return true;
            }
            catch (Exception) { bra = top = false; return false; }
        }
    }
}
