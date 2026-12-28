// What the program draws with Sixel: one switch per kind of use (UiApp.SixelUses), which a control or window may
// override for itself (Control.Sixel, Window.Sixel).
using System;

namespace NjTui {

    /// <summary>The kinds of Sixel pictures; each is switched on and off by itself.</summary>
    [Flags]
    public enum SixelUse {
        /// <summary>No Sixel pictures.</summary>
        None = 0,
        /// <summary>Window buttons, tool bar, check boxes, arrows and menu marks as small pictures.</summary>
        Symbols = 1,
        /// <summary>Seals as small badges.</summary>
        Seals = 2,
        /// <summary>Rounded tab edges.</summary>
        TabEdges = 4,
        /// <summary>Big text (headings, big cells and paragraphs) with real pixels.</summary>
        BigText = 8,
        /// <summary>Picture views (Raster automatic).</summary>
        Pictures = 16,
        /// <summary>Cells of a picture with more colors than the block characters can show (Screen.MixedCell).</summary>
        MixedCells = 32,
        /// <summary>Every kind.</summary>
        All = Symbols | Seals | TabEdges | BigText | Pictures | MixedCells
    }

    /// <summary>What a control or window says about Sixel for what it draws itself.</summary>
    public enum SixelChoice {
        /// <summary>The program's switches (inside another control or window: what that one says).</summary>
        Setting,
        /// <summary>Sixel for every kind, where the terminal can.</summary>
        On,
        /// <summary>No Sixel.</summary>
        Off
    }
}
