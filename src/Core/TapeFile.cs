using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;

namespace R3.Core
{
    internal enum Mark : byte { Rig = 1, Actor, Body, Node, Gone, Head, Moment, Shot, Sky, Aim, Level, Words, Burst, Extra, Fire, FireLoose, FireEnd, Pop, Ruin, Decoy, Watch, Pilot }

    public sealed class TapeWriter : IDisposable
    {
        internal const int Version = 5;
        internal static readonly byte[] Magic = Encoding.ASCII.GetBytes("R3TAPE");
        internal static readonly byte[] Tail = Encoding.ASCII.GetBytes("R3END");
        private const int BlockSize = 192 * 1024;

        private readonly Stream file;
        private readonly Thread worker;
        private readonly Queue<byte[]> queue = new Queue<byte[]>();
        private MemoryStream buffer = new MemoryStream(BlockSize + 4096);
        private BinaryWriter put;
        private float lastFlush, latest;
        private bool closing;
        private volatile Exception failure;

        public TapeWriter(Stream file, IDictionary<string, string> info)
        {
            this.file = file;
            put = new BinaryWriter(buffer, Encoding.UTF8);
            var header = new MemoryStream();
            var w = new BinaryWriter(header, Encoding.UTF8);
            w.Write(Magic);
            w.Write((byte)Version);
            w.Write(info.Count);
            foreach (var pair in info) { w.Write(pair.Key); w.Write(pair.Value ?? ""); }
            w.Flush();
            header.WriteTo(file);
            worker = new Thread(Work) { IsBackground = true, Name = "R3PLAY writer", Priority = ThreadPriority.BelowNormal };
            worker.Start();
        }

        public Exception Failure => failure;
        public long BytesWritten { get; private set; }

        public void Rig(Rig rig)
        {
            put.Write((byte)Mark.Rig);
            put.Write(rig.Id);
            put.Write(rig.Model);
            put.Write(rig.Paths.Length);
            foreach (string path in rig.Paths) put.Write(path);
        }

        public void Actor(Actor a)
        {
            put.Write((byte)Mark.Actor);
            put.Write(a.Id); put.Write(a.RigId); put.Write((byte)a.Kind);
            put.Write(a.Model); put.Write(a.Name); put.Write(a.Side);
            put.Write(a.Own); put.Write(a.Born);
            put.Write(a.PaintType); put.Write(a.PaintIndex); put.Write(a.PaintName);
            put.Write((ushort)a.Fittings.Length);
            foreach (Fitting f in a.Fittings)
            { put.Write((byte)f.Set); put.Write((byte)f.Point); put.Write(f.RigId); put.Write(f.Model); }
            Stamp(a.Born);
        }

        public void Body(int actor, Pose pose) { put.Write((byte)Mark.Body); put.Write(actor); Write(pose); }

        public void Node(int actor, int node, Pose pose)
        { put.Write((byte)Mark.Node); put.Write(actor); put.Write((ushort)node); Write(pose); }

        public void Gone(int actor, float time)
        { put.Write((byte)Mark.Gone); put.Write(actor); put.Write(time); Stamp(time); }

        public void Head(int actor, Pose pose) { put.Write((byte)Mark.Head); put.Write(actor); Write(pose); }

        public void Aim(int weapon, int owner, int target, float time)
        { put.Write((byte)Mark.Aim); put.Write(weapon); put.Write(owner); put.Write(target); put.Write(time); Stamp(time); }

        public void Moment(Moment m)
        {
            put.Write((byte)Mark.Moment);
            put.Write(m.Time); put.Write((byte)m.Kind); put.Write(m.ActorId); put.Write(m.Text ?? "");
            Write(m.Position); Write(m.Normal); put.Write(m.Size); put.Write(m.Surface);
            Stamp(m.Time);
        }

        public void Shot(Shot s)
        {
            put.Write((byte)Mark.Shot);
            put.Write(s.Time); put.Write(s.End); Write(s.From); Write(s.Velocity); Write(s.To); put.Write(s.Colour);
            Stamp(s.Time);
        }

        public void Sky(Sky s)
        {
            put.Write((byte)Mark.Sky);
            put.Write(s.Time); put.Write(s.Hour); put.Write(s.Weather); put.Write(s.CloudHeight);
            put.Write(s.WindSpeed); put.Write(s.WindHeading);
            Stamp(s.Time);
        }

        public void Level(int actor, int channel, float time, float value)
        { put.Write((byte)Mark.Level); put.Write(actor); put.Write(channel); put.Write(time); put.Write(value); Stamp(time); }

        public void Words(int actor, float time, string text)
        { put.Write((byte)Mark.Words); put.Write(actor); put.Write(time); put.Write(text ?? ""); Stamp(time); }

        public void Burst(int actor, Burst b)
        { put.Write((byte)Mark.Burst); put.Write(actor); put.Write(b.Node); put.Write(b.Start); put.Write(b.End); Stamp(b.End); }

        public void Extra(int actor, Extra e)
        { put.Write((byte)Mark.Extra); put.Write(actor); put.Write(e.Node); put.Write(e.Index); put.Write((byte)e.Kind); put.Write(e.Model ?? ""); }

        public void Fire(Fire f)
        {
            put.Write((byte)Mark.Fire);
            put.Write(f.Id); put.Write(f.Time); put.Write(f.Name); put.Write(f.Actor); put.Write(f.Node); Write(f.Position); Write(f.Rotation);
            Stamp(f.Time);
        }

        public void FireLoose(int fire, float time, Vec position)
        { put.Write((byte)Mark.FireLoose); put.Write(fire); put.Write(time); Write(position); Stamp(time); }

        public void FireEnd(int fire, float time) { put.Write((byte)Mark.FireEnd); put.Write(fire); put.Write(time); Stamp(time); }

        public void Pop(Pop p)
        { put.Write((byte)Mark.Pop); put.Write(p.Time); put.Write((byte)p.Kind); put.Write(p.Name ?? ""); Write(p.Position); Write(p.Rotation); Stamp(p.Time); }

        public void Ruin(Ruin r)
        {
            put.Write((byte)Mark.Ruin);
            put.Write(r.Time); put.Write(r.Standing); put.Write(r.Key ?? ""); put.Write(r.Model ?? ""); Write(r.Position); Write(r.Rotation);
            Stamp(r.Time);
        }

        public void Pilot(int actor, string name) { put.Write((byte)Mark.Pilot); put.Write(actor); put.Write(name); }

        public void Watch(Watch w) { put.Write((byte)Mark.Watch); put.Write(w.Time); put.Write(w.Actor); Stamp(w.Time); }

        public void Decoy(Decoy d)
        { put.Write((byte)Mark.Decoy); put.Write(d.Time); put.Write(d.Name ?? ""); Write(d.Position); Write(d.Velocity); Stamp(d.Time); }

        public void Tick(float time)
        {
            Stamp(time);
            if (buffer.Length < BlockSize && time - lastFlush < 3f) return;
            Flush();
            lastFlush = time;
        }

        public void Finish(float length)
        {
            Stamp(length);
            if (closing) return;
            Flush();
            lock (queue) { closing = true; Monitor.Pulse(queue); }
            worker.Join();
            try
            {
                if (failure == null)
                {
                    var w = new BinaryWriter(file);
                    w.Write((byte)'E'); w.Write(latest); w.Write(Tail); w.Flush();
                }
            }
            catch (Exception e) { failure = e; }
            finally { file.Dispose(); }
        }

        public void Dispose() => Finish(latest);

        private void Flush()
        {
            put.Flush();
            if (buffer.Length == 0) return;
            byte[] data = buffer.ToArray();
            buffer.SetLength(0);
            lock (queue) { queue.Enqueue(data); Monitor.Pulse(queue); }
        }

        private void Work()
        {
            while (true)
            {
                byte[] data;
                lock (queue)
                {
                    while (queue.Count == 0 && !closing) Monitor.Wait(queue);
                    if (queue.Count == 0) return;
                    data = queue.Dequeue();
                }
                if (failure != null) continue;
                try
                {
                    var packed = new MemoryStream();
                    using (var deflate = new DeflateStream(packed, CompressionLevel.Fastest, true)) deflate.Write(data, 0, data.Length);
                    byte[] bytes = packed.ToArray();
                    var w = new BinaryWriter(file);
                    w.Write((byte)'B'); w.Write(bytes.Length); w.Write(Checksum(bytes)); w.Write(bytes);
                    w.Flush(); file.Flush();
                    BytesWritten += bytes.Length + 9;
                }
                catch (Exception e) { failure = e; }
            }
        }

        private void Stamp(float time) { if (time > latest) latest = time; }

        private void Write(Vec v) { put.Write(v.X); put.Write(v.Y); put.Write(v.Z); }

        private void Write(Rot r)
        {
            r = r.Unit();
            put.Write((short)Math.Round(r.X * 32767)); put.Write((short)Math.Round(r.Y * 32767));
            put.Write((short)Math.Round(r.Z * 32767)); put.Write((short)Math.Round(r.W * 32767));
        }

        private void Write(Pose p)
        {
            put.Write(p.Time);
            Write(p.Position);
            Write(p.Rotation);
            put.Write((byte)p.State);
            Stamp(p.Time);
        }

        internal static uint Checksum(byte[] data)
        {
            uint hash = 2166136261;
            foreach (byte b in data) hash = (hash ^ b) * 16777619;
            return hash;
        }
    }

    public static class TapeReader
    {
        public static Tape Peek(Stream file)
        {
            var tape = new Tape();
            Header(new BinaryReader(file, Encoding.UTF8), tape);
            tape.Cut = true;
            if (file.Length - file.Position >= 10)
            {
                file.Seek(-10, SeekOrigin.End);
                var r = new BinaryReader(file);
                if (r.ReadByte() == 'E')
                {
                    float length = r.ReadSingle();
                    if (Same(r.ReadBytes(5), TapeWriter.Tail)) { tape.Length = length; tape.Cut = false; }
                }
            }
            return tape;
        }

        public static Tape Read(Stream file, Action<float> progress = null)
        {
            var tape = new Tape { Cut = true };
            var r = new BinaryReader(file, Encoding.UTF8);
            Header(r, tape);
            var fires = new Dictionary<int, Fire>();
            while (file.Position < file.Length)
            {
                byte kind = r.ReadByte();
                if (kind == 'E')
                {
                    byte[] rest = r.ReadBytes(9);
                    if (rest.Length == 9) { tape.Length = Math.Max(tape.Length, BitConverter.ToSingle(rest, 0)); tape.Cut = false; }
                    break;
                }
                if (kind != 'B' || file.Length - file.Position < 8) break;
                int size = r.ReadInt32();
                uint sum = r.ReadUInt32();
                if (size <= 0 || size > file.Length - file.Position) break;
                byte[] bytes = r.ReadBytes(size);
                if (TapeWriter.Checksum(bytes) != sum) break;
                var plain = new MemoryStream();
                using (var inflate = new DeflateStream(new MemoryStream(bytes), CompressionMode.Decompress)) inflate.CopyTo(plain);
                plain.Position = 0;
                Records(new BinaryReader(plain, Encoding.UTF8), tape, fires);
                progress?.Invoke((float)file.Position / file.Length);
            }
            tape.Shots.Sort((a, b) => a.Time.CompareTo(b.Time));
            tape.Moments.Sort((a, b) => a.Time.CompareTo(b.Time));
            tape.EndWeapons();
            foreach (Actor a in tape.Actors.Values) a.Bursts.Sort((x, y) => x.Start.CompareTo(y.Start));
            foreach (Actor a in tape.Actors.Values)
                if (a.Own || tape.Version < 5 && a.Kind == ActorKind.Aircraft && Actor.Signed(a.Name)) a.Player = true;
            if (tape.Version < 2) Director.FillIn(tape);
            return tape;
        }

        private static void Header(BinaryReader r, Tape tape)
        {
            if (!Same(r.ReadBytes(6), TapeWriter.Magic)) throw new InvalidDataException("This is not an R3PLAY recording.");
            byte version = r.ReadByte();
            if (version > TapeWriter.Version) throw new InvalidDataException("This recording was made by a newer version of R3PLAY.");
            tape.Version = version;
            int count = r.ReadInt32();
            if (count < 0 || count > 1000) throw new InvalidDataException("The recording's information is damaged.");
            for (int i = 0; i < count; i++) { string key = r.ReadString(); tape.Info[key] = r.ReadString(); }
        }

        private static void Records(BinaryReader r, Tape tape, Dictionary<int, Fire> fires)
        {
            Stream s = r.BaseStream;
            while (s.Position < s.Length)
            {
                var mark = (Mark)r.ReadByte();
                switch (mark)
                {
                    case Mark.Rig:
                    {
                        var rig = new Rig { Id = r.ReadInt32(), Model = r.ReadString(), Paths = new string[r.ReadInt32()] };
                        for (int i = 0; i < rig.Paths.Length; i++) rig.Paths[i] = r.ReadString();
                        tape.Rigs[rig.Id] = rig;
                        break;
                    }
                    case Mark.Actor:
                    {
                        var a = new Actor { Id = r.ReadInt32(), RigId = r.ReadInt32(), Kind = (ActorKind)r.ReadByte(),
                            Model = r.ReadString(), Name = r.ReadString(), Side = r.ReadString(), Own = r.ReadBoolean(), Born = r.ReadSingle(),
                            PaintType = r.ReadByte(), PaintIndex = r.ReadInt32(), PaintName = r.ReadString() };
                        a.Fittings = new Fitting[r.ReadUInt16()];
                        for (int i = 0; i < a.Fittings.Length; i++)
                            a.Fittings[i] = new Fitting { Set = r.ReadByte(), Point = r.ReadByte(), RigId = r.ReadInt32(), Model = r.ReadString() };
                        tape.Actors[a.Id] = a;
                        Extend(tape, a.Born);
                        break;
                    }
                    case Mark.Body:
                    {
                        int id = r.ReadInt32(); Pose pose = ReadPose(r, tape);
                        if (tape.Actors.TryGetValue(id, out Actor a)) a.Body.Add(pose);
                        break;
                    }
                    case Mark.Node:
                    {
                        int id = r.ReadInt32(), node = r.ReadUInt16(); Pose pose = ReadPose(r, tape);
                        if (!tape.Actors.TryGetValue(id, out Actor a)) break;
                        if (!a.Nodes.TryGetValue(node, out Track track)) a.Nodes[node] = track = new Track();
                        track.Add(pose);
                        break;
                    }
                    case Mark.Gone:
                    {
                        int id = r.ReadInt32(); float time = r.ReadSingle();
                        if (tape.Actors.TryGetValue(id, out Actor a)) a.Gone = time;
                        Extend(tape, time);
                        break;
                    }
                    case Mark.Aim:
                    {
                        int id = r.ReadInt32(), owner = r.ReadInt32(), target = r.ReadInt32(); float time = r.ReadSingle();
                        if (!tape.Actors.TryGetValue(id, out Actor a)) break;
                        if (owner >= 0) a.Owner = owner;
                        a.Aims.Add(new Aim { Time = time, Target = target });
                        break;
                    }
                    case Mark.Head:
                        tape.HeadActor = r.ReadInt32();
                        tape.Head.Add(ReadPose(r, tape));
                        break;
                    case Mark.Moment:
                    {
                        var m = new Moment { Time = r.ReadSingle(), Kind = (MomentKind)r.ReadByte(), ActorId = r.ReadInt32(), Text = r.ReadString(),
                            Position = ReadVec(r), Normal = ReadVec(r), Size = r.ReadSingle(), Surface = r.ReadByte() };
                        tape.Moments.Add(m);
                        Extend(tape, m.Time);
                        break;
                    }
                    case Mark.Shot:
                        tape.Shots.Add(new Shot { Time = r.ReadSingle(), End = r.ReadSingle(), From = ReadVec(r), Velocity = ReadVec(r),
                            To = ReadVec(r), Colour = r.ReadUInt32() });
                        break;
                    case Mark.Sky:
                        tape.Skies.Add(new Sky { Time = r.ReadSingle(), Hour = r.ReadSingle(), Weather = r.ReadSingle(),
                            CloudHeight = r.ReadSingle(), WindSpeed = r.ReadSingle(), WindHeading = r.ReadSingle() });
                        break;
                    case Mark.Level:
                    {
                        int id = r.ReadInt32(), channel = r.ReadInt32(); float time = r.ReadSingle(), value = r.ReadSingle();
                        Extend(tape, time);
                        if (!tape.Actors.TryGetValue(id, out Actor a)) break;
                        if (!a.Levels.TryGetValue(channel, out Levels levels)) a.Levels[channel] = levels = new Levels();
                        levels.Add(time, value);
                        break;
                    }
                    case Mark.Words:
                    {
                        int id = r.ReadInt32(); var words = new Words { Time = r.ReadSingle(), Text = r.ReadString() };
                        if (tape.Actors.TryGetValue(id, out Actor a)) a.Words.Add(words);
                        break;
                    }
                    case Mark.Burst:
                    {
                        int id = r.ReadInt32(); var burst = new Burst { Node = r.ReadInt32(), Start = r.ReadSingle(), End = r.ReadSingle() };
                        if (tape.Actors.TryGetValue(id, out Actor a)) a.Bursts.Add(burst);
                        break;
                    }
                    case Mark.Extra:
                    {
                        int id = r.ReadInt32(); var extra = new Extra { Node = r.ReadInt32(), Index = r.ReadInt32(), Kind = (ExtraKind)r.ReadByte(), Model = r.ReadString() };
                        if (tape.Actors.TryGetValue(id, out Actor a)) a.Extras.Add(extra);
                        break;
                    }
                    case Mark.Fire:
                    {
                        var fire = new Fire { Id = r.ReadInt32(), Time = r.ReadSingle(), Name = r.ReadString(), Actor = r.ReadInt32(), Node = r.ReadInt32(),
                            Position = ReadVec(r), Rotation = ReadRot(r) };
                        fires[fire.Id] = fire;
                        tape.Fires.Add(fire);
                        Extend(tape, fire.Time);
                        break;
                    }
                    case Mark.FireLoose:
                    {
                        int id = r.ReadInt32(); float time = r.ReadSingle(); Vec at = ReadVec(r);
                        if (fires.TryGetValue(id, out Fire fire)) { fire.Loose = time; fire.Rest = at; }
                        break;
                    }
                    case Mark.FireEnd:
                    {
                        int id = r.ReadInt32(); float time = r.ReadSingle();
                        if (fires.TryGetValue(id, out Fire fire)) fire.End = time;
                        break;
                    }
                    case Mark.Pop:
                        tape.Pops.Add(new Pop { Time = r.ReadSingle(), Kind = (PopKind)r.ReadByte(), Name = r.ReadString(), Position = ReadVec(r), Rotation = ReadRot(r) });
                        break;
                    case Mark.Ruin:
                        tape.Ruins.Add(new Ruin { Time = r.ReadSingle(), Standing = r.ReadBoolean(), Key = r.ReadString(), Model = r.ReadString(),
                            Position = ReadVec(r), Rotation = ReadRot(r) });
                        break;
                    case Mark.Pilot:
                    {
                        int id = r.ReadInt32(); string name = r.ReadString();
                        if (tape.Actors.TryGetValue(id, out Actor flown)) { flown.Player = true; flown.Name = name; }
                        break;
                    }
                    case Mark.Watch:
                        tape.Watches.Add(new Watch { Time = r.ReadSingle(), Actor = r.ReadInt32() });
                        break;
                    case Mark.Decoy:
                        tape.Decoys.Add(new Decoy { Time = r.ReadSingle(), Name = r.ReadString(), Position = ReadVec(r), Velocity = ReadVec(r) });
                        break;
                    default:
                        throw new InvalidDataException("Unknown data in the recording (" + (byte)mark + ").");
                }
            }
        }

        private static void Extend(Tape tape, float time) { if (time > tape.Length) tape.Length = time; }
        private static Vec ReadVec(BinaryReader r) => new Vec(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        private static Rot ReadRot(BinaryReader r) => new Rot(r.ReadInt16(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16()).Unit();

        private static Pose ReadPose(BinaryReader r, Tape tape)
        {
            var pose = new Pose { Time = r.ReadSingle(), Position = ReadVec(r),
                Rotation = ReadRot(r), State = (NodeState)r.ReadByte() };
            Extend(tape, pose.Time);
            return pose;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
