using System;
using System.IO;

namespace R3.Core
{
    public sealed class Keeper
    {
        public const float Every = 1;
        public const string Spare = ".bak";
        private readonly string file;
        private readonly Func<string> text;
        private string kept = "";
        private float wait = Every;
        private string problem = "";
        public Action<string> Trouble;
        public bool Failing => problem.Length > 0;

        public Keeper(string file, Func<string> text) { this.file = file; this.text = text; }

        public string Read(Func<string, bool> good)
        {
            if (!File.Exists(file)) return null;
            string found = File.ReadAllText(file);
            if (good(found)) return kept = found;
            File.Copy(file, file + ".damaged", true);
            kept = null;
            if (!File.Exists(file + Spare)) return null;
            found = File.ReadAllText(file + Spare);
            return good(found) ? found : null;
        }

        public bool Tick(float delta)
        {
            if ((wait -= delta) > 0) return false;
            wait = Every;
            return Save();
        }

        public bool Save()
        {
            try
            {
                string now = text() ?? "";
                if (now == kept) return false;
                if (now.Length == 0)
                {
                    if (File.Exists(file)) { if (kept != null) File.Copy(file, file + Spare, true); File.Delete(file); }
                }
                else
                {
                    string half = file + ".new";
                    File.WriteAllText(half, now);
                    if (!File.Exists(file)) File.Move(half, file);
                    else if (kept == null) { File.Delete(file); File.Move(half, file); }
                    else File.Replace(half, file, file + Spare, true);
                }
                kept = now; problem = "";
                return true;
            }
            catch (Exception e)
            {
                if (e.Message != problem) { problem = e.Message; Trouble?.Invoke(problem); }
                return false;
            }
        }
    }
}
