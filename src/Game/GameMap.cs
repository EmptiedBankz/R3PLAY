using NuclearOption.UIStyleSystem;
using R3.Core;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace R3.Game
{
    internal sealed class ReplayIcon : MapIcon
    {
        internal Puppet Unit;
        internal UnitDefinition Definition;
        internal GameMap Owner;

        public override FactionHQ GetHQ() => null;
        public override bool IsLocalPlayerAircraft() => false;
        public override void OnSelectIcon() { }
        public override void OnDeselectIcon() { }
        public override void OnRemoveIcon() { }
        public override string GetInfoText() => (Unit.Actor.Own ? "YOU\n" : "") + Unit.Actor.Name;

        public override Color GetColor()
        {
            ColorTheme colours = ThemeManager.Active.ColorTheme;
            if (Unit.Actor.Id == Owner.Watched) return Color.white;
            string side = Unit.Actor.Side;
            return side.Length == 0 || Owner.Home == null ? colours.MapIconNeutral : side == Owner.Home ? colours.MapIconFriendly : colours.MapIconHostile;
        }

        public override void ClickIcon(ClickSource clickSource)
        {
            if (SceneSingleton<DynamicMap>.i.IsCursorInMapRectangle()) Owner.Choose(Unit.Actor);
        }

        public override void UpdateIcon(float mapDisplayFactor, float mapInverseScale, Transform mapTransform, bool mapMaximized)
        {
            bool there = Unit.Visible;
            if (gameObject.activeSelf != there) gameObject.SetActive(there);
            if (!there) return;
            Vec world = Convert.ToWorld(Unit.Root.position);
            Transform face = iconImage.transform;
            globalPosition = new Vector3(world.X, world.Y, world.Z) * mapDisplayFactor;
            face.localPosition = new Vector3(globalPosition.x, globalPosition.z, 0);
            Vector3 size = Vector3.one * mapInverseScale * 15 * Definition.mapIconSize * SceneSingleton<MapOptions>.i.iconSize;
            if (Unit.Actor.Kind == ActorKind.Building)
            {
                Vector3 real = new Vector3(Definition.width, Definition.length, 1) * SceneSingleton<DynamicMap>.i.MetersToPixels();
                float least = mapInverseScale * 10;
                size = Mathf.Max(real.x, real.y) < least ? real.normalized * least : real;
            }
            face.localScale = size;
            face.eulerAngles = Definition.mapOrient ? new Vector3(0, 0, mapTransform.eulerAngles.z - Unit.Root.eulerAngles.y) : Vector3.zero;
            iconImage.color = GetColor();
        }
    }

    internal sealed class GameMap
    {
        internal static bool Opening { get; private set; }

        private readonly Stage stage;
        private readonly HashSet<int> drawn = new HashSet<int>();
        private DynamicMap filled;
        private float next;
        internal string Home { get; }
        internal int Watched => stage.Crew.Filmed?.Id ?? -1;

        internal GameMap(Stage stage)
        {
            this.stage = stage;
            foreach (Actor a in stage.Cast) if (a.Own) { Home = a.Side; break; }
            if (Home == null) Home = stage.Crew.Target?.Side;
        }

        internal bool Open => DynamicMap.mapMaximized;

        internal void Toggle() { if (Open) Close(); else Show(); }

        internal void Show()
        {
            DynamicMap map = SceneSingleton<DynamicMap>.i;
            if (map == null || Open) return;
            if (filled != map) { filled = map; drawn.Clear(); map.ClearMap(); }
            Fill(map);
            Opening = true;
            DynamicMap.AllowedToOpen = true;
            try { map.Maximize(); }
            finally { Opening = false; }
            Canvas canvas = map.maximizedMapCanvas;
            Plugin.Log.LogInfo($"Map opened: {drawn.Count} icons, on={map.isActiveAndEnabled}, canvas={canvas.isActiveAndEnabled}, picture={(map.mapImage.TryGetComponent(out Image i) && i.sprite != null)}, size={map.mapScaleCurrent}");
        }

        internal void Close()
        {
            if (Open && SceneSingleton<DynamicMap>.i != null) SceneSingleton<DynamicMap>.i.Minimize();
        }

        internal void Tick()
        {
            if (!Open || Time.unscaledTime < next) return;
            next = Time.unscaledTime + 0.25f;
            Fill(SceneSingleton<DynamicMap>.i);
        }

        private void Fill(DynamicMap map)
        {
            foreach (Puppet p in stage.Puppets.Values)
            {
                if (!drawn.Add(p.Actor.Id)) continue;
                if (!Encyclopedia.Lookup.TryGetValue(p.Actor.Model, out UnitDefinition definition) || definition.mapIconSize <= 0 || definition.mapIcon == null) continue;
                UnitMapIcon model = Object.Instantiate(map.unitMapIconPrefab, map.iconLayer.transform);
                GameObject body = model.gameObject;
                Image face = model.iconImage;
                Object.DestroyImmediate(model);
                body.name = "R3PLAY " + p.Actor.Name;
                body.transform.localScale = Vector3.one;
                body.transform.eulerAngles = Vector3.zero;
                var icon = body.AddComponent<ReplayIcon>();
                icon.Unit = p; icon.Definition = definition; icon.Owner = this; icon.iconImage = face;
                face.sprite = definition.mapIcon;
                face.raycastTarget = true;
                if (p.Actor.Kind == ActorKind.Aircraft) body.transform.SetAsLastSibling(); else if (p.Actor.Kind == ActorKind.Building) body.transform.SetAsFirstSibling();
                icon.UpdateIcon(map.mapDisplayFactor, 1 / map.mapImage.transform.localScale.x, map.mapImage.transform, true);
                map.mapIcons.Add(icon);
            }
        }

        internal void Choose(Actor actor)
        {
            CameraCrew crew = stage.Crew;
            crew.Follow(actor.Id);
            if (crew.Shot == Shoot.Free || crew.Shot == Shoot.Path) crew.Pick(Shoot.Orbit);
            Plugin.Ui?.Say("Spectating " + actor.Name);
        }
    }
}
