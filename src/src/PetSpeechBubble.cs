using Godot;
using MegaCrit.Sts2.Core.Localization.Fonts;

namespace TonyDuty;

/// <summary>Native speech art; only the two offer buttons consume input.</summary>
internal sealed class PetSpeechBubble : IDisposable
{
    internal const float LifetimeSeconds = 3f;
    private const int FontSize = 28;
    private const float HorizontalPadding = 38f;
    private const float MaximumJokeTextWidth = 600f;
    private const float TextTop = 14f;
    private const float ExtendedTextTop = 40f;
    private const float ExtendedBottomPadding = 110f;
    private const float ButtonWidth = 90f;
    private const float ButtonHeight = 44f;
    private const float ButtonGap = 20f;
    private static readonly Color Cream = new("FFF6E2");
    private readonly Control _root;
    private readonly TextureRect _background;
    private readonly NinePatchRect _ninePatch;
    private readonly Label _label;
    private readonly Font _font;
    private readonly Button _yes;
    private readonly Button _no;
    private Vector2 _logicalSize = new(188f, 120f);
    private Vector2 _labelSize = new(112f, 64f);
    private Vector2 _headCenter;
    private Vector2 _headHalf;
    private Rect2 _bounds;
    private IReadOnlyList<Rect2> _obstacles = Array.Empty<Rect2>();
    private IReadOnlyList<Rect2> _jokeFallbackObstacles = Array.Empty<Rect2>();
    private float _uiScale;
    private float _remaining;
    private bool _hasLayout;
    private bool _disposed;
    private string _text = string.Empty;
    private float _lastTextWidth = -1;

    internal bool IsActive => !_disposed && _remaining > 0;
    internal bool IsVisible => IsActive && GodotObject.IsInstanceValid(_root)
        && _root.IsVisibleInTree();
    internal string? CurrentKey { get; private set; }
    internal bool IsJoke { get; private set; }
    internal bool IsOffer { get; private set; }
    internal event Action<bool>? JokeChoice;

    private PetSpeechBubble(Control root, TextureRect background, NinePatchRect ninePatch, Label label, Font font,
        Button yes, Button no)
    {
        _root = root;
        _background = background;
        _ninePatch = ninePatch;
        _label = label;
        _font = font;
        _yes = yes;
        _no = no;
        _yes.Pressed += () => Choose(true);
        _no.Pressed += () => Choose(false);
    }

    internal static PetSpeechBubble Create(CanvasLayer layer)
    {
        // Resolve every shared native resource before adding a node to the layer.
        var texture = ResourceLoader.Load<Texture2D>("res://images/packed/vfx/speech_bubble3.png")
            ?? throw new InvalidDataException("Missing native speech bubble texture.");
        var shader = ResourceLoader.Load<Shader>("res://shaders/hsv.gdshader")
            ?? throw new InvalidDataException("Missing native speech bubble shader.");
        var font = FontManager.GetSubstituteFont("zhs", FontType.Regular)
            ?? throw new InvalidDataException("Missing native Chinese regular font.");
        var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter("h", 1f);
        material.SetShaderParameter("s", 0.9f);
        material.SetShaderParameter("v", 0.5f);
        var root = new Control
        {
            Name = "TonyPetSpeechBubble", Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            FocusMode = Control.FocusModeEnum.None
        };
        var background = new TextureRect
        {
            Name = "NativeSpeechBackground", Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            FocusMode = Control.FocusModeEnum.None,
            Material = material
        };
        var ninePatch = new NinePatchRect
        {
            Name = "NativeExtendedSpeechBackground", Texture = texture,
            Visible = false, DrawCenter = true,
            // The native 420x285 texture's tail lies wholly left of x=210
            // and below y=175. Keep it in the fixed lower-left patch.
            PatchMarginLeft = 210, PatchMarginRight = 48,
            PatchMarginTop = 60, PatchMarginBottom = 110,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            FocusMode = Control.FocusModeEnum.None,
            Material = material
        };
        var label = new Label
        {
            Name = "SpeechText", Position = new Vector2(HorizontalPadding, 14f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            FocusMode = Control.FocusModeEnum.None
        };
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", FontSize);
        label.AddThemeColorOverride("font_color", Cream);
        label.AddThemeColorOverride("font_shadow_color", new Color(0f, 0f, 0f, 0.5f));
        label.AddThemeConstantOverride("shadow_offset_x", 2);
        label.AddThemeConstantOverride("shadow_offset_y", 2);
        label.AddThemeConstantOverride("line_spacing", 0);
        var yes = CreateChoiceButton("JokeYes", "是", font);
        var no = CreateChoiceButton("JokeNo", "否", font);
        root.AddChild(background);
        root.AddChild(ninePatch);
        root.AddChild(label);
        root.AddChild(yes);
        root.AddChild(no);
        var bubble = new PetSpeechBubble(root, background, ninePatch, label, font, yes, no);
        try
        {
            // Sibling of the avatar: dragging/spinning the head cannot rotate text.
            layer.AddChild(root);
            return bubble;
        }
        catch
        {
            bubble.Dispose();
            throw;
        }
    }

    private static Button CreateChoiceButton(string name, string text, Font font)
    {
        var button = new Button
        {
            Name = name, Text = text, Visible = false, Disabled = true,
            Size = new Vector2(ButtonWidth, ButtonHeight),
            MouseFilter = Control.MouseFilterEnum.Stop,
            FocusMode = Control.FocusModeEnum.None
        };
        button.AddThemeFontOverride("font", font);
        button.AddThemeFontSizeOverride("font_size", FontSize);
        return button;
    }

    internal bool Show(string key)
    {
        if (_disposed || (IsActive && !IsJoke && !IsOffer && CurrentKey == key)) return false;
        PetSpeechLine line = PetSpeech.GetLine(key);
        ClearMode();
        CurrentKey = line.Key;
        _remaining = LifetimeSeconds;
        _text = _label.Text = line.Text;
        _label.AutowrapMode = TextServer.AutowrapMode.Off;
        _label.HorizontalAlignment = HorizontalAlignment.Center;
        _label.VerticalAlignment = VerticalAlignment.Center;
        _label.Position = new Vector2(HorizontalPadding, TextTop);
        float textWidth = _font.GetStringSize(line.Text, HorizontalAlignment.Left, -1, FontSize).X;
        _logicalSize = new Vector2(Math.Max(188f, MathF.Ceiling(textWidth) + HorizontalPadding * 2), 120f);
        _labelSize = new Vector2(_logicalSize.X - HorizontalPadding * 2, 64f);
        ApplyControlSizes();
        if (_hasLayout) RefreshLayout();
        PetSpeech.RequestVoice(key);
        return true;
    }

    internal bool ShowOffer(float seconds)
        => ShowOffer(PetSpeech.JokeOffer, seconds, PetSpeech.Yes, PetSpeech.No);

    internal bool ShowOffer(string key, float seconds, string yesKey, string noKey)
    {
        if (_disposed || !float.IsFinite(seconds) || seconds <= 0) return false;
        PetSpeechLine line = PetSpeech.GetLine(key);
        ClearMode();
        IsOffer = true;
        _background.Visible = false;
        _ninePatch.Visible = true;
        CurrentKey = line.Key;
        _label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text = _label.Text = line.Text;
        _remaining = seconds;
        _yes.Text = PetSpeech.GetLine(yesKey).Text;
        _no.Text = PetSpeech.GetLine(noKey).Text;
        _yes.Visible = _no.Visible = true;
        _yes.Disabled = _no.Disabled = false;
        LayoutExtendedText();
        if (_hasLayout) RefreshLayout();
        PetSpeech.RequestVoice(line.Key);
        return true;
    }

    internal bool ShowJoke(PetJoke joke, float seconds)
    {
        if (_disposed || joke is null || string.IsNullOrWhiteSpace(joke.Text)
            || !float.IsFinite(seconds) || seconds <= 0) return false;
        ClearMode();
        IsJoke = true;
        _background.Visible = false;
        _ninePatch.Visible = true;
        CurrentKey = joke.Id;
        _label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text = _label.Text = FormatJokeText(joke.Text);
        _remaining = seconds;
        LayoutExtendedText();
        if (_hasLayout) RefreshLayout();
        return true;
    }

    internal bool ShowOfferRaw(string id, string text, float seconds, string yesKey, string noKey)
    {
        if (_disposed || string.IsNullOrWhiteSpace(text) || !float.IsFinite(seconds) || seconds <= 0) return false;
        ClearMode();
        IsOffer = true;
        _background.Visible = false;
        _ninePatch.Visible = true;
        CurrentKey = id;
        _label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text = _label.Text = FormatJokeText(text);
        _remaining = seconds;
        _yes.Text = PetSpeech.GetLine(yesKey).Text;
        _no.Text = PetSpeech.GetLine(noKey).Text;
        _yes.Visible = _no.Visible = true;
        _yes.Disabled = _no.Disabled = false;
        LayoutExtendedText();
        if (_hasLayout) RefreshLayout();
        return true;
    }

    internal bool ShowRaw(string id, string text, float seconds)
    {
        if (_disposed || string.IsNullOrWhiteSpace(text)
            || !float.IsFinite(seconds) || seconds <= 0) return false;
        ClearMode();
        IsJoke = true;
        _background.Visible = false;
        _ninePatch.Visible = true;
        CurrentKey = id;
        _label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _text = _label.Text = FormatJokeText(text);
        _remaining = seconds;
        LayoutExtendedText();
        if (_hasLayout) RefreshLayout();
        return true;
    }

    internal static string FormatJokeText(string text)
        => string.Join("\n", text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n').Where(line => !string.IsNullOrWhiteSpace(line)));

    private void Choose(bool accepted)
    {
        if (!IsActive || !IsOffer) return;
        // Clear first: a callback may immediately display the joke or refusal.
        Hide();
        JokeChoice?.Invoke(accepted);
    }

    private void ClearMode()
    {
        IsJoke = IsOffer = false;
        _background.Visible = true;
        _ninePatch.Visible = false;
        _yes.Visible = _no.Visible = false;
        _yes.Disabled = _no.Disabled = true;
        _lastTextWidth = -1;
    }

    private void LayoutExtendedText()
    {
        if (!IsJoke && !IsOffer) return;
        float availableWidth = _hasLayout && _uiScale > 0
            ? _bounds.Size.X / _uiScale - HorizontalPadding * 2 : MaximumJokeTextWidth;
        float preferredWidth = IsJoke ? MaximumJokeTextWidth
            : Math.Max(ButtonWidth * 2 + ButtonGap,
                MathF.Ceiling(_font.GetStringSize(_text, fontSize: FontSize).X));
        float textWidth = Math.Max(FontSize * 2,
            Math.Min(preferredWidth, availableWidth));
        if (_lastTextWidth == textWidth) return;
        _lastTextWidth = textWidth;
        _label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _label.HorizontalAlignment = IsJoke ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        _label.VerticalAlignment = VerticalAlignment.Top;
        _label.Position = new Vector2(HorizontalPadding, ExtendedTextTop);
        // Match WordSmart's mandatory, word-boundary, and adaptive line breaks.
        Vector2 measured = _font.GetMultilineStringSize(_text,
            HorizontalAlignment.Left, textWidth, FontSize, -1,
            TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound
                | TextServer.LineBreakFlag.Adaptive);
        float textHeight = MathF.Ceiling(Math.Max(_font.GetHeight(FontSize), measured.Y)) + 4f;
        float choiceHeight = IsOffer ? 12f + ButtonHeight : 0f;
        _logicalSize = new Vector2(Math.Max(188f, textWidth + HorizontalPadding * 2),
            Math.Max(120f, ExtendedTextTop + textHeight + choiceHeight + ExtendedBottomPadding));
        _labelSize = new Vector2(textWidth, textHeight);
        ApplyControlSizes();
        float buttonsX = (_logicalSize.X - ButtonWidth * 2 - ButtonGap) * 0.5f;
        float buttonsY = ExtendedTextTop + textHeight + 12f;
        _yes.Position = new Vector2(buttonsX, buttonsY);
        _no.Position = new Vector2(buttonsX + ButtonWidth + ButtonGap, buttonsY);
    }

    private void ApplyControlSizes()
    {
        // Godot may still clamp this frame's requested size to the preceding
        // text/wrap minimum. Reapply the target on later layouts after the
        // native minimum cache updates, including when returning to short text.
        _label.Size = _labelSize;
        _root.Size = _background.Size = _logicalSize;
        _ninePatch.Size = _logicalSize;
    }

    internal void Advance(float delta)
    {
        if (!IsActive || !float.IsFinite(delta) || delta <= 0) return;
        if ((IsJoke || IsOffer) && !IsVisible) return;
        _remaining = Math.Max(0, _remaining - delta);
        if (_remaining > 0) return;
        bool declined = IsOffer;
        Hide();
        if (declined) JokeChoice?.Invoke(false);
    }

    internal void Hide()
    {
        if (_disposed) return;
        _remaining = 0;
        CurrentKey = null;
        ClearMode();
        _root.Visible = false;
    }

    internal void UpdateLayout(Vector2 headCenter, Vector2 headHalf, Rect2 bounds,
        IReadOnlyList<Rect2> obstacles, float uiScale, IReadOnlyList<Rect2>? jokeFallbackObstacles = null)
    {
        if (_disposed) return;
        _headCenter = headCenter;
        _headHalf = headHalf;
        _bounds = bounds;
        _obstacles = obstacles;
        _jokeFallbackObstacles = jokeFallbackObstacles ?? obstacles;
        _uiScale = uiScale;
        _hasLayout = true;
        RefreshLayout();
    }

    private void RefreshLayout()
    {
        if (IsJoke || IsOffer) LayoutExtendedText();
        if (!IsActive)
        {
            _root.Visible = false;
            return;
        }
        ApplyControlSizes();
        bool placed = TryPlace(_headCenter, _headHalf, _bounds, _obstacles,
            _uiScale, _logicalSize, out Rect2 rectangle);
        if (!placed && (IsJoke || IsOffer))
            placed = TryPlaceExtended(_headCenter, _headHalf, _bounds, _obstacles,
                _uiScale, _logicalSize, out rectangle);
        // Full jokes are click-through. If creatures occupy the remaining free
        // space, allow text over their visuals while still protecting controls.
        // Offers retain strict avoidance because their buttons consume clicks.
        if (!placed && IsJoke)
            placed = TryPlace(_headCenter, _headHalf, _bounds, _jokeFallbackObstacles,
                _uiScale, _logicalSize, out rectangle)
                || TryPlaceExtended(_headCenter, _headHalf, _bounds, _jokeFallbackObstacles,
                    _uiScale, _logicalSize, out rectangle);
        if (!placed)
        {
            _root.Visible = false;
            return;
        }
        _root.Position = rectangle.Position;
        _root.Scale = Vector2.One * _uiScale;
        _root.Rotation = 0;
        bool flip = rectangle.GetCenter().X < _headCenter.X;
        _background.FlipH = flip;
        _ninePatch.Scale = new Vector2(flip ? -1f : 1f, 1f);
        _ninePatch.Position = new Vector2(flip ? _logicalSize.X : 0f, 0f);
        _root.Visible = true;
    }

    internal static bool TryPlace(Vector2 headCenter, Vector2 headHalf, Rect2 bounds,
        IReadOnlyList<Rect2> obstacles, float uiScale, Vector2 logicalSize, out Rect2 rectangle)
    {
        rectangle = default;
        if (!float.IsFinite(uiScale) || uiScale <= 0 || !headCenter.IsFinite()
            || !headHalf.IsFinite() || !bounds.Position.IsFinite() || !bounds.Size.IsFinite()
            || !logicalSize.IsFinite()) return false;
        Vector2 size = logicalSize * uiScale;
        if (size.X <= 0 || size.Y <= 0 || size.X > bounds.Size.X || size.Y > bounds.Size.Y) return false;
        float gap = 18f * uiScale;
        int preferredSide = headCenter.X <= bounds.GetCenter().X ? 1 : -1;
        for (int sideIndex = 0; sideIndex < 2; sideIndex++)
        {
            int side = sideIndex == 0 ? preferredSide : -preferredSide;
            float x = side > 0 ? headCenter.X + headHalf.X + gap
                : headCenter.X - headHalf.X - gap - size.X;
            float desiredY = headCenter.Y - size.Y * 0.55f;
            float y = Math.Clamp(desiredY, bounds.Position.Y, bounds.End.Y - size.Y);
            var candidate = new Rect2(new Vector2(x, y), size);
            if (IsClear(candidate, bounds, obstacles)) { rectangle = candidate; return true; }
            foreach (Rect2 obstacle in obstacles)
            {
                foreach (float edgeY in new[] { obstacle.Position.Y - size.Y - gap, obstacle.End.Y + gap })
                {
                    float adjustedY = Math.Clamp(edgeY, bounds.Position.Y, bounds.End.Y - size.Y);
                    if (Math.Abs(adjustedY - desiredY) > size.Y * 0.45f) continue;
                    candidate = new Rect2(new Vector2(x, adjustedY), size);
                    if (IsClear(candidate, bounds, obstacles)) { rectangle = candidate; return true; }
                }
            }
        }
        // A narrow gap beside a card may still leave enough space immediately
        // above/below the head. Never move the avatar or cover a gameplay control.
        for (int verticalIndex = 0; verticalIndex < 2; verticalIndex++)
        {
            float y = verticalIndex == 0 ? headCenter.Y - headHalf.Y - gap - size.Y
                : headCenter.Y + headHalf.Y + gap;
            float desiredX = headCenter.X - size.X * 0.5f;
            float x = Math.Clamp(desiredX, bounds.Position.X, bounds.End.X - size.X);
            var candidate = new Rect2(new Vector2(x, y), size);
            if (IsClear(candidate, bounds, obstacles)) { rectangle = candidate; return true; }
            foreach (Rect2 obstacle in obstacles)
            {
                foreach (float edgeX in new[] { obstacle.Position.X - size.X - gap, obstacle.End.X + gap })
                {
                    float adjustedX = Math.Clamp(edgeX, bounds.Position.X, bounds.End.X - size.X);
                    if (Math.Abs(adjustedX - desiredX) > size.X * 0.45f) continue;
                    candidate = new Rect2(new Vector2(adjustedX, y), size);
                    if (IsClear(candidate, bounds, obstacles)) { rectangle = candidate; return true; }
                }
            }
        }
        return false;
    }

    internal static bool TryPlaceExtended(Vector2 headCenter, Vector2 headHalf, Rect2 bounds,
        IReadOnlyList<Rect2> obstacles, float uiScale, Vector2 logicalSize, out Rect2 rectangle)
    {
        rectangle = default;
        if (!float.IsFinite(uiScale) || uiScale <= 0 || !headCenter.IsFinite()
            || !headHalf.IsFinite() || !bounds.Position.IsFinite() || !bounds.Size.IsFinite()
            || !logicalSize.IsFinite()) return false;
        Vector2 size = logicalSize * uiScale;
        if (size.X <= 0 || size.Y <= 0 || size.X > bounds.Size.X || size.Y > bounds.Size.Y) return false;
        float gap = 18f * uiScale;
        var headRectangle = new Rect2(headCenter - headHalf, headHalf * 2).Grow(gap);
        var xs = new HashSet<float>();
        var ys = new HashSet<float>();
        float minX = bounds.Position.X;
        float maxX = bounds.End.X - size.X;
        float minY = bounds.Position.Y;
        float maxY = bounds.End.Y - size.Y;
        void AddX(float x) { if (float.IsFinite(x)) xs.Add(Math.Clamp(x, minX, maxX)); }
        void AddY(float y) { if (float.IsFinite(y)) ys.Add(Math.Clamp(y, minY, maxY)); }
        void AddEdges(Rect2 obstacle)
        {
            AddX(obstacle.Position.X - size.X - gap);
            AddX(obstacle.End.X + gap);
            AddY(obstacle.Position.Y - size.Y - gap);
            AddY(obstacle.End.Y + gap);
        }
        AddX(minX); AddX(maxX); AddX(headCenter.X - size.X * 0.5f);
        AddY(minY); AddY(maxY); AddY(headCenter.Y - size.Y * 0.5f);
        AddEdges(new Rect2(headCenter - headHalf, headHalf * 2));
        foreach (Rect2 obstacle in obstacles) AddEdges(obstacle);
        float bestDistance = float.PositiveInfinity;
        // Obstacle-edge intersections cover spaces farther from the head without
        // moving it, drawing over controls, or clipping any joke text.
        foreach (float x in xs)
        foreach (float y in ys)
        {
            var candidate = new Rect2(new Vector2(x, y), size);
            float distance = candidate.GetCenter().DistanceSquaredTo(headCenter);
            if (distance >= bestDistance || candidate.Intersects(headRectangle)
                || !IsClear(candidate, bounds, obstacles)) continue;
            rectangle = candidate;
            bestDistance = distance;
        }
        return float.IsFinite(bestDistance);
    }

    private static bool IsClear(Rect2 rectangle, Rect2 bounds, IReadOnlyList<Rect2> obstacles)
    {
        if (!bounds.Encloses(rectangle)) return false;
        foreach (Rect2 obstacle in obstacles)
            if (rectangle.Intersects(obstacle, includeBorders: true)) return false;
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        Hide();
        _disposed = true;
        JokeChoice = null;
        _obstacles = Array.Empty<Rect2>();
        _jokeFallbackObstacles = Array.Empty<Rect2>();
        if (!GodotObject.IsInstanceValid(_root) || _root.IsQueuedForDeletion()) return;
        if (_root.IsInsideTree()) _root.QueueFree();
        else _root.Free();
    }
}
