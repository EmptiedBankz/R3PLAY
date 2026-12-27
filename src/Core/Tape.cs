using System.Collections.Generic;

namespace R3.Core
{
    public enum ActorKind : byte { Other, Aircraft, Missile, Vehicle, Ship, Building, Person }

    public sealed class Rig
    {
        public int Id;
        public string Model = "";
        public string[] Paths = new string[0];
    }

    public struct Fitting
    {
        public int Set, Point, RigId;
        public string Model;
    }

    public sealed class Actor
    {
        public int Id, RigId;
        public ActorKind Kind;
        public string Model = "", Name = "", Side = "";
        public bool Own;
        public bool Player;
        internal static bool Signed(string name) => name.EndsWith("]") && name.LastIndexOf(" [") > 0;
        public string Pilot => !Player ? "" : Signed(Name) ? Name.Substring(0, Name.LastIndexOf(" [")) : Name;
        public float Born, Gone = float.MaxValue;
        public byte PaintType;
        public int PaintIndex;
        public string PaintName = "";
        public Fitting[] Fittings = new Fitting[0];
        public int Owner = -1;
        public readonly List<Aim> Aims = new List<Aim>();
        public readonly Track Body = new Track();
        public readonly Dictionary<int, Track> Nodes = new Dictionary<int, Track>();
        public readonly Dictionary<int, Levels> Levels = new Dictionary<int, Levels>();
        public readonly List<Words> Words = new List<Words>();
        public readonly List<Burst> Bursts = new List<Burst>();
        public readonly List<Extra> Extras = new List<Extra>();
        public float Level(int channel, float time, float otherwise) => Levels.TryGetValue(channel, out Levels l) ? l.At(time, otherwise) : otherwise;
        public string WordsAt(float time)
        {
            string text = null;
            foreach (Words w in Words) { if (w.Time > time) break; text = w.Text; }
            return text;
        }
        public bool Present(float time) => time >= Born && time < Gone;
    }

    public struct Aim { public float Time; public int Target; }

    public enum MomentKind : byte { Blast, Lost, Launch, Marker }

    public struct Moment
    {
        public float Time, Size;
        public MomentKind Kind;
        public int ActorId;
        public string Text;
        public Vec Position, Normal;
        public byte Surface;
    }

    public struct Shot
    {
        public float Time, End;
        public Vec From, Velocity, To;
        public uint Colour;

        public Vec At(float time)
        {
            float life = End - Time;
            if (life <= 0) return From;
            float dt = time - Time, k = dt / life;
            Vec miss = To - (From + Velocity * life);
            return From + Velocity * dt + miss * (k * k);
        }
    }

    public struct Sky { public float Time, Hour, Weather, CloudHeight, WindSpeed, WindHeading; }

    public sealed class Tape
    {
        public readonly Dictionary<string, string> Info = new Dictionary<string, string>();
        public readonly Dictionary<int, Rig> Rigs = new Dictionary<int, Rig>();
        public readonly Dictionary<int, Actor> Actors = new Dictionary<int, Actor>();
        public readonly List<Moment> Moments = new List<Moment>();
        public readonly List<Shot> Shots = new List<Shot>();
        public readonly List<Sky> Skies = new List<Sky>();
        public readonly List<Fire> Fires = new List<Fire>();
        public readonly List<Pop> Pops = new List<Pop>();
        public readonly List<Ruin> Ruins = new List<Ruin>();
        public readonly List<Decoy> Decoys = new List<Decoy>();
        public readonly List<Watch> Watches = new List<Watch>();
        public List<string> Players()
        {
            var names = new List<string>();
            string own = null;
            foreach (Actor a in Actors.Values)
            {
                if (!a.Player || a.Body.Count == 0) continue;
                if (a.Own) own = a.Pilot;
                if (!names.Contains(a.Pilot)) names.Add(a.Pilot);
            }
            names.Sort((a, b) => a == own ? b == own ? 0 : -1 : b == own ? 1 : string.Compare(a, b, System.StringComparison.OrdinalIgnoreCase));
            return names;
        }
        public Actor PlaneOf(string pilot, float time)
        {
            Actor next = null, last = null;
            foreach (Actor a in Actors.Values)
            {
                if (!a.Player || a.Body.Count == 0 || a.Pilot != pilot) continue;
                if (a.Present(time)) return a;
                if (a.Born > time) { if (next == null || a.Born < next.Born) next = a; }
                else if (last == null || a.Born > last.Born) last = a;
            }
            return next ?? last;
        }
        public void EndWeapons()
        {
            foreach (Moment m in Moments)
                if (m.Kind == MomentKind.Blast && Actors.TryGetValue(m.ActorId, out Actor hit) && hit.Kind == ActorKind.Missile && m.Time < hit.Gone) hit.Gone = m.Time;
            foreach (Actor a in Actors.Values)
            {
                if (a.Kind != ActorKind.Missile || a.Body.Count < 2) continue;
                int i = a.Body.Count - 1;
                while (i > 0 && (a.Body[i].Position - a.Body[i - 1].Position).Length < 3 * (a.Body[i].Time - a.Body[i - 1].Time)) i--;
                float still = a.Body[i].Time;
                if (still > a.Born && System.Math.Min(a.Gone, a.Body.End) - still > 1) a.Gone = still;
            }
        }
        public int WatchedAt(float time)
        {
            int id = Watches.Count > 0 ? Watches[0].Actor : -1;
            foreach (Watch w in Watches) { if (w.Time > time) break; id = w.Actor; }
            return id;
        }
        public readonly Track Head = new Track();
        public int HeadActor = -1;
        public int Version;
        public float Length;
        public bool Cut;

        public string Get(string key, string fallback = "") => Info.TryGetValue(key, out string v) ? v : fallback;

        public int MomentAfter(float time)
        {
            int low = 0, high = Moments.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (Moments[middle].Time <= time) low = middle + 1; else high = middle;
            }
            return low;
        }

        public Sky SkyAt(float time)
        {
            if (Skies.Count == 0) return new Sky { Hour = 12, CloudHeight = 1800 };
            int i = Skies.Count - 1;
            while (i > 0 && Skies[i].Time > time) i--;
            Sky a = Skies[i];
            if (i + 1 >= Skies.Count || time <= a.Time) return a;
            Sky b = Skies[i + 1];
            float t = (time - a.Time) / (b.Time - a.Time), hours = b.Hour - a.Hour;
            if (hours < -12) hours += 24; else if (hours > 12) hours -= 24;
            a.Hour = (a.Hour + hours * t + 24) % 24;
            a.Weather += (b.Weather - a.Weather) * t;
            a.CloudHeight += (b.CloudHeight - a.CloudHeight) * t;
            return a;
        }
    }
}
