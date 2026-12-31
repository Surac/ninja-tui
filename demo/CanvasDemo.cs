using System;
using System.Collections.Generic;
using NjTui;

/// <summary>A small picture in memory that the canvas of the demo draws and paints into.</summary>
sealed class DemoPicture : IPixelDocument {
    readonly int[] _rgb = new int[64 * 32];
    readonly byte[] _cover = new byte[64 * 32];

    /// <inheritdoc/>
    public event Action<Rect> Changed;

    /// <inheritdoc/>
    public int Width {
        get { return 64; }
    }

    /// <inheritdoc/>
    public int Height {
        get { return 32; }
    }

    /// <summary>A red bar on a transparent ground.</summary>
    public DemoPicture() {
        for (int y = 12; y < 20; y++) {
            for (int x = 8; x < 56; x++) {
                _rgb[y * 64 + x] = 0xC03030;
                _cover[y * 64 + x] = 255;
            }
        }
    }

    /// <inheritdoc/>
    public void Row(int y, int x0, int count, int[] rgb, byte[] cover) {
        for (int i = 0; i < count; i++) {
            rgb[i] = _rgb[y * 64 + x0 + i];
            cover[i] = _cover[y * 64 + x0 + i];
        }
    }

    /// <summary>Paints one pixel.</summary>
    public void Set(int x, int y, int color) {
        if (x < 0 || y < 0 || x >= 64 || y >= 32) {
            return;
        }
        _rgb[y * 64 + x] = color;
        _cover[y * 64 + x] = 255;
        Changed?.Invoke(new Rect(x, y, 1, 1));
    }
}

/// <summary>The pen of the canvas demo: paints the pixels under the held button.</summary>
sealed class DemoPen : ITool {
    readonly DemoPicture _picture;

    /// <summary>A pen on a picture.</summary>
    public DemoPen(DemoPicture picture) {
        _picture = picture;
    }

    /// <inheritdoc/>
    public string Name {
        get { return "Pen"; }
    }

    /// <inheritdoc/>
    public char Key {
        get { return 'p'; }
    }

    /// <inheritdoc/>
    public string Icon {
        get { return "*"; }
    }

    /// <inheritdoc/>
    public IconPicture Picture {
        get { return null; }
    }

    /// <inheritdoc/>
    public void Options(ToolOptions bar) {
    }

    /// <inheritdoc/>
    public bool Press(ToolContext c) {
        _picture.Set(c.X, c.Y, 0x202020);
        return true;
    }

    /// <inheritdoc/>
    public void Drag(ToolContext c) {
        _picture.Set(c.X, c.Y, 0x202020);
    }

    /// <inheritdoc/>
    public void Release(ToolContext c) {
    }

    /// <inheritdoc/>
    public void Hover(ToolContext c) {
    }

    /// <inheritdoc/>
    public IEnumerable<Rect> Overlay {
        get { return null; }
    }
}
