using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Qashqai {
    internal static class Embedded {
        const string Prefix = "files/";
        static readonly object gate = new object();
        static string root;

        public static string Root {
            get {
                lock (gate) {
                    if (root == null) root = Extract(Path.Combine(Settings.Folder, "files"));
                    return root;
                }
            }
        }
        public static string Path0(string relative) {
            string r = Root;
            if (r == null) return null;
            string path = Path.Combine(r, relative.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(path) || Directory.Exists(path) ? path : null;
        }
        internal static string Extract(string target) {
            var assembly = Assembly.GetExecutingAssembly();
            var names = assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).ToArray();
            if (names.Length == 0) return null;
            try {
                foreach (string name in names) {
                    string path = Path.Combine(target, name.Substring(Prefix.Length).Replace('/', Path.DirectorySeparatorChar));
                    using (var input = assembly.GetManifestResourceStream(name)) {
                        var data = new byte[input.Length];
                        int read = 0;
                        while (read < data.Length) { int n = input.Read(data, read, data.Length - read); if (n <= 0) break; read += n; }
                        if (File.Exists(path) && new FileInfo(path).Length == data.Length && File.ReadAllBytes(path).SequenceEqual(data)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(path));
                        string temp = path + ".tmp";
                        File.WriteAllBytes(temp, data);
                        if (File.Exists(path)) File.Delete(path);
                        File.Move(temp, path);
                    }
                }
                return target;
            } catch (Exception e) {
                Journal.Write("Встроенные файлы не распакованы: " + e.Message);
                return Directory.Exists(target) ? target : null;
            }
        }
    }
}
