using System;
using UnityEngine;

namespace Freeman
{
    // Cell order in Tools/Freeman/workshop-icons.svg. All controls share one bundled texture.
    internal enum WorkshopIcon
    {
        Wave, Import, Test, Play, Pause, Back, Forward, Zoom,
        TrimStart, TrimEnd, Notes, Path, Project, Tap, Flick, Hold,
        Select, Move, Facing, Strike, Jump, Retime, Delete, Point,
        Split, Draw, AttachTap, AttachFlick, HoldEnd, DeletePoint, Cancel, Previous,
        Next, Save, Home, Library, Rounded, Disc, Pin, ZoomOut
    }

    internal sealed class WorkshopIcons : IDisposable
    {
        public static readonly Color Blue = new Color(.29f, .68f, 1f);
        public static readonly Color Coral = new Color(1f, .49f, .54f);
        public static readonly Color Mint = new Color(.36f, .88f, .74f);

        readonly Texture2D sheet = Resources.Load<Texture2D>("FreemanUI/WorkshopIcons");
        readonly Sprite[] sprites = new Sprite[40];

        public Sprite this[WorkshopIcon icon]
        {
            get
            {
                int index = (int)icon;
                if (sprites[index]) return sprites[index];
                int cell = sheet.width / 8;
                int pad = icon is WorkshopIcon.Rounded or WorkshopIcon.Disc ? cell / 16 : 0;
                int side = cell - pad * 2;
                var region = new Rect(index % 8 * cell + pad, sheet.height - (index / 8 + 1) * cell + pad, side, side);
                var border = icon == WorkshopIcon.Rounded ? Vector4.one * (cell / 4) : Vector4.zero;
                return sprites[index] = Sprite.Create(sheet, region, new Vector2(.5f, .5f), 100, 0,
                    SpriteMeshType.FullRect, border);
            }
        }

        public void Dispose()
        {
            foreach (var sprite in sprites)
                if (sprite) UnityEngine.Object.Destroy(sprite);
        }
    }
}
