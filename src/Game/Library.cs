using System;
using System.Collections.Generic;
using System.IO;
using R3.Core;

namespace R3.Game
{
    internal sealed class Recording
    {
        internal string File, Name, Mission, Problem;
        internal DateTime Made;
        internal long Size;
        internal float Length;
        internal bool Cut;
    }

    internal static class Library
    {
        internal const string Extension = ".r3t";
        internal static string Folder => Path.Combine(BepInEx.Paths.GameRootPath, "R3PLAY Recordings");

        internal static List<Recording> List()
        {
            var list = new List<Recording>();
            if (!Directory.Exists(Folder)) return list;
            foreach (string file in Directory.GetFiles(Folder, "*" + Extension))
            {
                var item = new Recording { File = file, Name = Path.GetFileNameWithoutExtension(file) };
                try
                {
                    var info = new FileInfo(file);
                    item.Made = info.CreationTime; item.Size = info.Length;
                    using (FileStream stream = Open(file))
                    {
                        Tape tape = TapeReader.Peek(stream);
                        item.Length = tape.Length; item.Cut = tape.Cut; item.Mission = tape.Get("mission");
                        if (DateTime.TryParse(tape.Get("made"), null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime made)) item.Made = made.ToLocalTime();
                    }
                }
                catch (Exception e) { item.Problem = e.Message; }
                list.Add(item);
            }
            return list;
        }

        internal static FileStream Open(string file) => new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);

        internal static string FreePath(string folder, string name)
        {
            name = Clean(name);
            string path = Path.Combine(folder, name + Extension);
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, name + " (" + i + ")" + Extension);
            return path;
        }

        internal static string Clean(string name)
        {
            foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, ' ');
            name = name.Trim().TrimEnd('.');
            if (name.Length > 80) name = name.Substring(0, 80).Trim();
            return name.Length == 0 ? "Recording" : name;
        }

        internal static string Rename(Recording item, string name)
        {
            try
            {
                if (Clean(name) == item.Name) return null;
                string target = FreePath(Folder, name);
                File.Move(item.File, target);
                foreach (string kind in Extras) if (File.Exists(Path.ChangeExtension(item.File, kind))) File.Move(Path.ChangeExtension(item.File, kind), Path.ChangeExtension(target, kind));
                return null;
            }
            catch (Exception e) { return "Could not rename it: " + e.Message; }
        }

        internal static string Delete(Recording item)
        {
            try
            {
                File.Delete(item.File);
                foreach (string kind in Extras) if (File.Exists(Path.ChangeExtension(item.File, kind))) File.Delete(Path.ChangeExtension(item.File, kind));
                return null;
            }
            catch (Exception e) { return "Could not delete it: " + e.Message; }
        }

        private static readonly string[] Extras = { ".r3cam", ".r3light", ".r3edit", ".r3cam.bak", ".r3light.bak", ".r3edit.bak", ".r3cam.damaged", ".r3light.damaged", ".r3edit.damaged" };
        internal static string ReelFile(string recording) => Path.ChangeExtension(recording, ".r3edit");
        internal static string LampFile(string recording) => Path.ChangeExtension(recording, ".r3light");
        internal static string RailFile(string recording) => Path.ChangeExtension(recording, ".r3cam");
    }
}
