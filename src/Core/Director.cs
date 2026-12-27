using System;
using System.Collections.Generic;

namespace R3.Core
{
    public enum Angle : byte { Chase, Orbit, Cockpit, Flyby, Wing, Nose, Weapon, Impact, Shooter }

    public struct Scene
    {
        public float Start, End, Size;
        public Angle Angle;
        public int Actor, Other;
        public Vec Spot;
        public int Roll;
    }

    public struct DirectorRules
    {
        public float Rest;
        public bool Weapons, Shooters;
    }

    public static class Director
    {
        private const float BeforeShot = 3.5f, AfterShot = 2f, SameShooter = 75f;
        private const float BeforeImpact = 1.8f, AfterImpact = 4.5f, BeforeAirHit = 0.6f, AfterAirHit = 5f, AfterMiss = 0.4f;

        public static List<Scene> Plan(Tape tape, int starId, DirectorRules rules, int seed)
        {
            var film = new List<Scene>();
            if (!tape.Actors.TryGetValue(starId, out Actor star) || star.Body.Count == 0) return film;
            var random = new Random(seed);
            var blasts = new Dictionary<int, Moment>();
            foreach (Moment m in tape.Moments) if (m.Kind == MomentKind.Blast && !blasts.ContainsKey(m.ActorId)) blasts[m.ActorId] = m;
            var weapons = new List<Actor>();
            foreach (Actor a in tape.Actors.Values) if (a.Kind == ActorKind.Missile && a.Body.Count > 0) weapons.Add(a);
            weapons.Sort((a, b) => a.Born != b.Born ? a.Born.CompareTo(b.Born) : a.Id.CompareTo(b.Id));

            var follows = new List<Scene>();
            var hits = new List<Scene>();
            if (rules.Weapons) Weapons(tape, star, weapons, blasts, rules.Rest, follows, hits);
            var threats = new List<Scene>();
            if (rules.Shooters) Threats(tape, star, weapons, hits, threats);

            film.AddRange(hits);
            film.AddRange(threats);
            foreach (Scene follow in follows) Around(follow, threats, film, random);
            film.Sort((a, b) => a.Start.CompareTo(b.Start));
            return Fill(tape, star, film, random);
        }

        public static int At(List<Scene> film, float time)
        {
            int low = 0, high = film.Count - 1, found = -1;
            while (low <= high)
            {
                int middle = (low + high) / 2;
                if (film[middle].Start <= time) { found = middle; low = middle + 1; } else high = middle - 1;
            }
            return found >= 0 && time < film[found].End ? found : -1;
        }

        public static Actor TargetOf(Tape tape, Actor weapon)
        {
            for (int i = weapon.Aims.Count - 1; i >= 0; i--)
                if (tape.Actors.TryGetValue(weapon.Aims[i].Target, out Actor a) && a.Body.Count > 0) return a;
            return null;
        }

        private static bool InAir(Actor a) => a != null && (a.Kind == ActorKind.Aircraft || a.Kind == ActorKind.Missile);

        private static void Weapons(Tape tape, Actor star, List<Actor> all, Dictionary<int, Moment> blasts, float rest, List<Scene> follows, List<Scene> hits)
        {
            float free = 0;
            for (int i = 0; i < all.Count; i++)
            {
                Actor first = all[i];
                if (first.Owner != star.Id || first.Born < free) continue;
                Actor weapon = first;
                for (int k = i; k < all.Count && all[k].Born <= first.Born + 3; k++)
                    if (all[k].Owner == star.Id && Worth(tape, all[k], blasts) > Worth(tape, weapon, blasts)) weapon = all[k];

                Actor target = TargetOf(tape, weapon);
                float stop = Math.Min(weapon.Gone, tape.Length);
                var follow = new Scene { Start = weapon.Born + 0.1f, End = stop, Angle = Angle.Weapon, Actor = weapon.Id, Other = target?.Id ?? -1 };
                float done = stop;
                if (blasts.TryGetValue(weapon.Id, out Moment blast))
                {
                    bool close = Reached(target, blast);
                    if (!close && (InAir(target) || !Landed(blast)))
                    {
                        follow.End = done = Math.Min(blast.Time + AfterMiss, tape.Length);
                    }
                    else if (InAir(target))
                    {
                        if (target.Gone > blast.Time + 1)
                        {
                            follow.End = blast.Time - BeforeAirHit;
                            done = Math.Min(Math.Min(blast.Time + AfterAirHit, target.Gone + 1), tape.Length);
                            hits.Add(new Scene { Start = Math.Max(weapon.Born, follow.End), End = done, Angle = Angle.Chase, Actor = target.Id, Other = weapon.Id, Roll = 1 });
                        }
                        else
                        {
                            done = Math.Min(blast.Time + 3, tape.Length);
                            hits.Add(Look(weapon, target, blast, Math.Max(weapon.Born, blast.Time - 1), done));
                            follow.End = hits[hits.Count - 1].Start;
                        }
                    }
                    else
                    {
                        done = Math.Min(blast.Time + AfterImpact, tape.Length);
                        follow.End = Math.Max(weapon.Born, blast.Time - BeforeImpact);
                        hits.Add(Look(weapon, target, blast, follow.End, done));
                    }
                }
                if (follow.End - follow.Start > 0.5f) follows.Add(follow);
                free = done + Math.Max(0.5f, rest);
            }
        }

        private static bool Landed(Moment blast) => (blast.Surface & 6) != 0 || blast.Position.Y < 0.1f;

        private static bool Reached(Actor target, Moment blast)
        {
            if (target == null) return false;
            float far = (target.Body.At(blast.Time, true).Position - blast.Position).Length;
            if (Landed(blast)) return far < 150;
            return far < 25 + 6 * (float)Math.Pow(Math.Max(0, blast.Size), 1.0 / 3) || far < 150 && target.Gone >= blast.Time && target.Gone < blast.Time + 1;
        }

        private static Scene Look(Actor weapon, Actor target, Moment blast, float from, float to) => new Scene
        { Start = from, End = to, Angle = Angle.Impact, Actor = weapon.Id, Other = target?.Id ?? -1, Spot = blast.Position, Size = blast.Size };

        private static int Worth(Tape tape, Actor weapon, Dictionary<int, Moment> blasts)
        {
            if (!blasts.TryGetValue(weapon.Id, out Moment blast)) return 0;
            Actor target = TargetOf(tape, weapon);
            if (target == null) return 1;
            return Reached(target, blast) ? 3 : Landed(blast) ? 2 : 1;
        }

        private static void Threats(Tape tape, Actor star, List<Actor> all, List<Scene> hits, List<Scene> threats)
        {
            var seen = new Dictionary<int, float>();
            float free = 0;
            foreach (Actor missile in all)
            {
                if (!missile.Aims.Exists(a => a.Target == star.Id) || !star.Present(missile.Born)) continue;
                if (!tape.Actors.TryGetValue(missile.Owner, out Actor shooter) || shooter.Id == star.Id || shooter.Body.Count == 0) continue;
                if (seen.TryGetValue(shooter.Id, out float last) && missile.Born < last + SameShooter) continue;
                var scene = new Scene { Start = Math.Max(missile.Born - BeforeShot, shooter.Born), End = Math.Min(missile.Born + AfterShot, tape.Length),
                    Angle = Angle.Shooter, Actor = shooter.Id, Other = missile.Id };
                if (missile.Born - scene.Start < 0.8f || scene.Start < free) continue;
                if (hits.Exists(h => h.Start < scene.End && h.End > scene.Start)) continue;
                threats.Add(scene);
                seen[shooter.Id] = missile.Born;
                free = scene.End + 3;
            }
        }

        private static void Around(Scene follow, List<Scene> threats, List<Scene> film, Random random)
        {
            float at = follow.Start;
            foreach (Scene threat in threats)
            {
                if (threat.End <= at || threat.Start >= follow.End) continue;
                Split(follow, at, threat.Start, film, random);
                at = threat.End;
            }
            Split(follow, at, follow.End, film, random);
        }

        private static void Split(Scene follow, float from, float to, List<Scene> film, Random random)
        {
            if (to - from < 1.2f) return;
            int roll = 0;
            while (from < to)
            {
                float end = from + 6 + (float)random.NextDouble() * 4;
                if (to - end < 4) end = to;
                Scene part = follow;
                part.Start = from; part.End = end;
                part.Roll = end >= to ? 0 : roll = (roll + 1 + random.Next(2)) % 3;
                film.Add(part);
                from = end;
            }
        }

        private static List<Scene> Fill(Tape tape, Actor star, List<Scene> events, Random random)
        {
            var film = new List<Scene>();
            float at = star.Born, stop = Math.Min(star.Gone, tape.Length);
            Angle before = Angle.Impact;
            void Ordinary(float from, float to)
            {
                to = Math.Min(to, stop);
                while (to - from > 0.01f)
                {
                    float end = from + 6 + (float)random.NextDouble() * 6;
                    if (to - end < 3.5f) end = to;
                    before = Pick(star, from, before, random);
                    film.Add(new Scene { Start = from, End = end, Angle = before, Actor = star.Id, Other = -1, Roll = random.Next(1, 10000) });
                    from = end;
                }
            }
            foreach (Scene next in events)
            {
                Scene scene = next;
                if (scene.Start < at) scene.Start = at;
                if (scene.End - scene.Start < 0.3f) continue;
                float gap = scene.Start - at;
                if (gap > 0 && gap < 1.5f && film.Count > 0 && film[film.Count - 1].Angle != Angle.Weapon)
                { Scene longer = film[film.Count - 1]; longer.End = scene.Start; film[film.Count - 1] = longer; }
                else if (gap > 0) Ordinary(at, scene.Start);
                film.Add(scene);
                at = scene.End;
            }
            Ordinary(at, stop);
            return film;
        }

        private static Angle Pick(Actor star, float time, Angle before, Random random)
        {
            var bag = new List<Angle> { Angle.Chase, Angle.Orbit };
            if (star.Body.Velocity(time + 0.5f).Length > 15) bag.Add(Angle.Flyby);
            if (star.Kind == ActorKind.Aircraft) { bag.Add(Angle.Cockpit); bag.Add(Angle.Wing); bag.Add(Angle.Nose); }
            bag.Remove(before);
            return bag[random.Next(bag.Count)];
        }

        public static void FillIn(Tape tape)
        {
            var blasts = new Dictionary<int, Moment>();
            foreach (Moment m in tape.Moments) if (m.Kind == MomentKind.Blast && !blasts.ContainsKey(m.ActorId)) blasts[m.ActorId] = m;
            var rivals = new List<Actor>();
            foreach (Actor a in tape.Actors.Values)
                if (a.Body.Count > 0 && a.Side.Length > 0 && a.Kind != ActorKind.Missile && a.Kind != ActorKind.Other && a.Kind != ActorKind.Person) rivals.Add(a);
            foreach (Actor weapon in tape.Actors.Values)
            {
                if (weapon.Kind != ActorKind.Missile || weapon.Body.Count == 0 || weapon.Aims.Count > 0) continue;
                foreach (Moment m in tape.Moments)
                    if (m.Kind == MomentKind.Launch && Math.Abs(m.Time - weapon.Born) < 0.002f && m.Text == weapon.Name) { weapon.Owner = m.ActorId; break; }
                int target = Guess(tape, weapon, rivals, blasts);
                if (target >= 0) weapon.Aims.Add(new Aim { Time = weapon.Born, Target = target });
            }
        }

        private static int Guess(Tape tape, Actor weapon, List<Actor> rivals, Dictionary<int, Moment> blasts)
        {
            bool Rival(Actor a) => a.Side != weapon.Side && weapon.Side.Length > 0;
            int best = -1; float least = 150;
            if (blasts.TryGetValue(weapon.Id, out Moment blast))
            {
                foreach (Actor a in rivals)
                {
                    if (!Rival(a) || !a.Present(blast.Time - 0.2f)) continue;
                    float far = (a.Body.At(blast.Time, true).Position - blast.Position).Length;
                    if (far < least) { least = far; best = a.Id; }
                }
                if (best >= 0) return best;
            }
            float stop = Math.Min(Math.Min(weapon.Gone, tape.Length), blast.Time > 0 ? blast.Time : float.MaxValue);
            float step = Math.Max(0.25f, (stop - weapon.Born) / 200);
            least = 500;
            foreach (Actor a in rivals)
            {
                if (!Rival(a) || a.Kind != ActorKind.Aircraft) continue;
                for (float t = weapon.Born; t < stop; t += step)
                {
                    if (!a.Present(t)) continue;
                    float far = (a.Body.At(t).Position - weapon.Body.At(t).Position).Length;
                    if (far < least) { least = far; best = a.Id; }
                }
            }
            if (best >= 0) return best;
            float late = Math.Max(weapon.Born, stop - 0.3f), nearest = 0.98f;
            Vec way = weapon.Body.Velocity(late), from = weapon.Body.At(late).Position;
            if (way.Length < 1) return -1;
            foreach (Actor a in rivals)
            {
                if (!Rival(a) || !a.Present(late) || way.Y > 0 && a.Kind != ActorKind.Aircraft) continue;
                Vec to = a.Body.At(late).Position - from;
                float along = (to.X * way.X + to.Y * way.Y + to.Z * way.Z) / (Math.Max(1, to.Length) * way.Length);
                if (along > nearest) { nearest = along; best = a.Id; }
            }
            return best;
        }
    }
}
