using System.Collections.Generic;
using UnityEngine;

/// <summary>Shared IMGUI palette and spacing for the docked viewer tools.</summary>
public sealed class ViewerUIStyle
{
    public readonly Color Background = new Color(0.055f, 0.075f, 0.105f);
    public readonly Color Panel = new Color(0.08f, 0.105f, 0.145f);
    public readonly Color Border = new Color(0.16f, 0.205f, 0.27f);
    public readonly Color Accent = new Color(0.32f, 0.82f, 0.78f);
    public readonly GUISkin Skin;
    public readonly GUIStyle Title, Muted, Section, Selected, Rail, RailSelected, Badge;
    readonly List<Texture2D> textures = new List<Texture2D>();
    readonly Font font;

    public ViewerUIStyle(GUISkin source)
    {
        Skin = Object.Instantiate(source);
        Skin.hideFlags = HideFlags.HideAndDontSave;
        font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "Segoe UI", "Arial" }, 14);
        Skin.font = font;
        Color text = new Color(0.85f, 0.9f, 0.96f);
        foreach (GUIStyle style in new[] { Skin.label, Skin.button, Skin.toggle, Skin.textField, Skin.textArea, Skin.box })
        {
            style.font = font;
            style.fontSize = 14;
            style.normal.textColor = text;
            style.hover.textColor = Color.white;
            style.active.textColor = Color.white;
            style.focused.textColor = Color.white;
            style.onNormal.textColor = Accent;
            style.wordWrap = true;
            style.margin = new RectOffset(0, 0, 4, 4);
        }
        Skin.label.padding = new RectOffset(0, 0, 3, 3);
        Skin.button.fixedHeight = 34;
        Skin.button.padding = new RectOffset(12, 12, 5, 5);
        Skin.button.border = new RectOffset(8, 8, 8, 8);
        Skin.button.normal.background = Rounded(new Color(0.145f, 0.19f, 0.25f));
        Skin.button.hover.background = Rounded(new Color(0.2f, 0.28f, 0.35f));
        Skin.button.active.background = Rounded(new Color(0.15f, 0.37f, 0.4f));
        Skin.button.focused.background = Skin.button.hover.background;
        Skin.textField.normal.background = Skin.textArea.normal.background = Rounded(Background);
        Skin.textField.border = Skin.textArea.border = new RectOffset(8, 8, 8, 8);
        Skin.textField.padding = Skin.textArea.padding = new RectOffset(10, 10, 8, 8);
        Skin.textField.fixedHeight = 34;
        Skin.box.normal.background = Rounded(new Color(0.11f, 0.15f, 0.2f));
        Skin.box.border = new RectOffset(8, 8, 8, 8);
        Skin.box.padding = new RectOffset(12, 12, 10, 10);
        Skin.horizontalSlider.fixedHeight = 20;
        Skin.horizontalSlider.normal.background = Rounded(Border);
        Skin.horizontalSlider.border = new RectOffset(8, 8, 8, 8);
        Skin.horizontalSlider.padding = new RectOffset(0, 0, 6, 6);
        Skin.horizontalSliderThumb.fixedWidth = 12;
        Skin.horizontalSliderThumb.fixedHeight = 20;
        Skin.horizontalSliderThumb.normal.background = Rounded(Accent);
        Skin.horizontalSliderThumb.hover.background = Skin.horizontalSliderThumb.normal.background;
        Skin.horizontalSliderThumb.active.background = Skin.horizontalSliderThumb.normal.background;
        Skin.horizontalSliderThumb.border = new RectOffset(6, 6, 6, 6);
        Skin.settings.cursorColor = Accent;
        Title = new GUIStyle(Skin.label) { fontSize = 21, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        Muted = new GUIStyle(Skin.label) { fontSize = 12, normal = { textColor = new Color(0.52f, 0.62f, 0.72f) } };
        Section = new GUIStyle(Skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, normal = { textColor = Accent }, margin = new RectOffset(0, 0, 16, 8) };
        Selected = new GUIStyle(Skin.button) { normal = { background = Rounded(new Color(0.12f, 0.32f, 0.34f)), textColor = Accent } };
        Rail = new GUIStyle(Skin.button) { fontSize = 13, fixedHeight = 48, padding = new RectOffset(2, 2, 2, 2), normal = { background = null, textColor = new Color(0.58f, 0.68f, 0.79f) } };
        RailSelected = new GUIStyle(Rail) { normal = { background = Selected.normal.background, textColor = Accent } };
        Badge = new GUIStyle(Skin.box) { fontSize = 12, alignment = TextAnchor.MiddleCenter, normal = { textColor = Accent } };
    }

    Texture2D Rounded(Color color)
    {
        const int size = 20;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = Mathf.Max(6.5f - x, x - 12.5f, 0f), dy = Mathf.Max(6.5f - y, y - 12.5f, 0f);
            Color pixel = color;
            pixel.a *= Mathf.Clamp01(7.2f - Mathf.Sqrt(dx * dx + dy * dy));
            pixels[y * size + x] = pixel;
        }
        texture.SetPixels(pixels);
        texture.Apply();
        textures.Add(texture);
        return texture;
    }

    public static void Fill(Rect rect, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    public void Dispose()
    {
        foreach (Texture2D texture in textures) Object.Destroy(texture);
        Object.Destroy(Skin);
        Object.Destroy(font);
    }
}
