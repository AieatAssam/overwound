using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Overwound.EditorTools
{
    /// <summary>Keeps one batch-mode editor alive and runs static methods named in a file, so a look at a shader change takes seconds.</summary>
    public static class PreviewServer
    {
        const string Dir = "Builds/server";
        static double _next;

        [InitializeOnLoadMethod]
        static void Hook()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-previewServer") >= 0) EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (EditorApplication.timeSinceStartup < _next) return;
            _next = EditorApplication.timeSinceStartup + .1;
            string request = Dir + "/request", running = Dir + "/running", done = Dir + "/done";
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.isPlaying && !File.Exists(request)) return;
            if (EditorApplication.isPlaying) { EditorApplication.ExitPlaymode(); return; }
            if (File.Exists(request))
            {
                if (File.Exists(running)) File.Delete(running);
                File.Move(request, running);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                return; // a script change reloads the domain here and the next tick continues from the file
            }
            if (!File.Exists(running)) return;
            string[] lines = File.ReadAllLines(running); File.Delete(running);
            if (lines.Length == 1 && lines[0] == "quit") { EditorApplication.Exit(0); return; }
            string result = "ok";
            if (EditorUtility.scriptCompilationFailed) result = "compile errors";
            else
                try
                {
                    Args = lines;
                    int dot = lines[0].LastIndexOf('.');
                    Type t = typeof(PreviewServer).Assembly.GetType("Overwound.EditorTools." + lines[0].Substring(0, dot));
                    t.GetMethod(lines[0].Substring(dot + 1)).Invoke(null, null);
                }
                catch (Exception e) { result = (e.InnerException ?? e).ToString(); }
            if (Defer && result == "ok") return;
            Finish(result);
        }

        /// <summary>Set by methods that need more frames. They call Finish themselves.</summary>
        public static bool Defer;
        public static void Finish(string result) { Defer = false; File.WriteAllText(Dir + "/done", result); }

        /// <summary>Line 0 is the method, the rest are key=value.</summary>
        public static string[] Args;
        public static string Arg(string key, string fallback)
        {
            if (Args != null) foreach (string l in Args) if (l.StartsWith(key + "=", StringComparison.Ordinal)) return l.Substring(key.Length + 1);
            return fallback;
        }
    }
}
