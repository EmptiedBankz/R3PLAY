using System;
using System.Collections.Generic;
using UnityEngine;

namespace R3.Game
{
    internal sealed class Skeleton
    {
        internal struct Piece { public string Path; public int Parent; public bool Costume; }
        internal readonly string Model;
        internal readonly List<Piece> Pieces = new List<Piece>();

        internal Skeleton(string model, GameObject prefab)
        {
            Model = model;
            var costume = new HashSet<Renderer>();
            if (prefab.TryGetComponent(out Aircraft aircraft))
            {
                if (aircraft.cockpitRenderers != null) costume.UnionWith(aircraft.cockpitRenderers);
                if (aircraft.exteriorRenderers != null) costume.UnionWith(aircraft.exteriorRenderers);
            }
            foreach (SlingloadHook hook in prefab.GetComponentsInChildren<SlingloadHook>(true))
            {
                if (hook.hook != null) hooks.Add(hook.hook);
                if (hook.winch != null) hooks.Add(hook.winch);
            }
            Add(prefab.transform, -1, "", costume);
        }

        private void Add(Transform at, int parent, string path, HashSet<Renderer> costume)
        {
            var seen = new Dictionary<string, int>();
            for (int i = 0; i < at.childCount; i++)
            {
                Transform child = at.GetChild(i);
                seen.TryGetValue(child.name, out int twin);
                seen[child.name] = twin + 1;
                if (!Shown(child) || Pieces.Count >= ushort.MaxValue / 4) continue;
                string own = path + (path.Length > 0 ? "/" : "") + child.name.Replace('/', '_') + (twin > 0 ? "#" + twin : "");
                bool dressed = child.TryGetComponent(out Renderer r) && (costume.Contains(r) || r is SkinnedMeshRenderer);
                Pieces.Add(new Piece { Path = own, Parent = parent, Costume = dressed });
                Add(child, Pieces.Count - 1, own, costume);
            }
        }

        private bool Shown(Transform t) =>
            t.GetComponentInChildren<Renderer>(true) != null || t.GetComponentInChildren<Light>(true) != null
            || t.GetComponentInChildren<Gun>(true) != null || hooks.Exists(h => h.IsChildOf(t));
        private readonly List<Transform> hooks = new List<Transform>();

        internal string[] Paths()
        {
            var paths = new string[Pieces.Count];
            for (int i = 0; i < paths.Length; i++) paths[i] = Pieces[i].Path;
            return paths;
        }

        internal static Transform[] Find(Transform root, string[] paths, Func<string, Transform> strayed = null)
        {
            var found = new Transform[paths.Length];
            var known = new Dictionary<string, Transform>(paths.Length);
            for (int i = 0; i < paths.Length; i++)
            {
                int cut = paths[i].LastIndexOf('/');
                Transform parent = cut < 0 ? root : known.TryGetValue(paths[i].Substring(0, cut), out Transform p) ? p : null;
                string name = paths[i].Substring(cut + 1);
                int mark = name.LastIndexOf('#'), skip = 0;
                string plain = name;
                if (mark > 0 && int.TryParse(name.Substring(mark + 1), out skip)) plain = name.Substring(0, mark); else skip = 0;
                Transform match = parent == null ? null : Child(parent, plain, skip);
                if (match == null && strayed != null) match = strayed(plain);
                known[paths[i]] = found[i] = match;
            }
            return found;
        }

        private static Transform Child(Transform parent, string name, int skip)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name.Replace('/', '_') == name && skip-- == 0) return child;
            }
            return null;
        }
    }
}
