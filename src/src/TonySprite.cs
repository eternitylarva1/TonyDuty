using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Localization.Fonts;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace TonyDuty;

/// <summary>作者主动问的一句话：两个按钮，答复后回调。超时算「否」。RawText 非空时显示动态文本。</summary>
internal sealed record PetAsk(string Key, string? RawText, float Seconds, Action<bool> OnAnswer);

/// <summary>A run-owned pet; native hit testing and visual movement never use gameplay RNG.</summary>
public static class TonySprite
{
    private const string ResourceName = "TonyDuty.TonyHead.png";
    private const string LayerName = "TonySpriteLayer";
    private static readonly ConditionalWeakTable<Node, Flight> Active = new();
    private static ImageTexture? _texture;
    private static Rect2 _region;
    private static bool _loadFailed;
    private static readonly Dictionary<TonyExpression, (ImageTexture Texture, Rect2 Region)> Expressions = new();
    private static readonly Dictionary<PetFace, (ImageTexture Texture, Rect2 Region)> Faces = new();
    private static readonly HashSet<PetFace> FailedFaces = new();
    private static readonly Dictionary<Texture2D, (Bitmap Mask, AtlasTexture HitTexture)> HitTextures = new();
    private static readonly HashSet<TonyExpression> FailedExpressions = new();

    // Call after Harmony.PatchAll. Workshop loading may finish after NRun._Ready.
    public static void AttachExistingRun()
    {
        if (NRun.Instance is { } run && GodotObject.IsInstanceValid(run) && run.IsNodeReady())
            ScheduleAttach(run);
    }

    private static void ScheduleAttach(NRun run)
        => Callable.From(() => { AttachTo(run); }).CallDeferred();

    // Also usable by an isolated Godot host, without invoking the real NRun setup.
    internal static CanvasLayer? AttachTo(Node owner)
    {
        if (!GodotObject.IsInstanceValid(owner) || !owner.IsInsideTree() || owner.IsQueuedForDeletion())
            return null;
        if (Active.TryGetValue(owner, out Flight? existing)) return existing.Layer;
        if (owner.GetNodeOrNull<CanvasLayer>(LayerName) is { } attached) return attached;
        Flight? flight = null;
        try
        {
            if (!LoadTexture()) return null;
            flight = new Flight(owner, _texture!, _region);
            Active.Add(owner, flight);
            flight.Start();
            return flight.Layer;
        }
        catch (Exception error)
        {
            flight?.Dispose();
            Active.Remove(owner);
            GD.PushWarning($"[TonyDuty] Could not attach Tony decoration: {error.Message}");
            return null;
        }
    }

    // External pause hook retained for compatibility; bubbles do not freeze gestures.
    internal static void SetSpeaking(Node owner, bool speaking)
    {
        if (Active.TryGetValue(owner, out Flight? flight)) flight.Speaking = speaking;
    }

    internal static void SayAfterCardRemoval()
    {
        if (TestMode.IsOn) return;
        // 删牌吐槽是普通反应，走统一冷却（同类 22 秒/同句 25 秒），不要绕过。
        SpeechDirector.Say("card_removed", PetSpeech.CardRemoved);
    }

    /// <summary>从任意地方排一句台词；气泡可见时才真正显示，不会打断战斗。</summary>
    internal static void SayKey(string key)
    {
        if (TestMode.IsOn) return;
        try
        {
            if (NRun.Instance is { } run && GodotObject.IsInstanceValid(run)
                && Active.TryGetValue(run, out Flight? flight))
                flight.QueueSpeech(key);
        }
        catch { } // 装饰性功能永远不能把异常带进游戏逻辑。
    }

    /// <summary>排一句动态文本（更新日志等），用同一套气泡显示。</summary>
    internal static void SayRaw(string text, float seconds = 6f)
    {
        if (TestMode.IsOn) return;
        try
        {
            if (NRun.Instance is { } run && GodotObject.IsInstanceValid(run)
                && Active.TryGetValue(run, out Flight? flight))
                flight.QueueRawSpeech(text, seconds);
        }
        catch { }
    }

    /// <summary>
    /// 小特效：在桌宠身边弹一枚游戏自带的图标并往上飘散（钱 / 卡 / 升级 / 删牌 / 稀有）。
    /// 只用游戏现有素材，纯装饰，出错不影响游戏。
    /// </summary>
    internal static void Fx(string key)
    {
        if (TestMode.IsOn) return;
        try
        {
            if (NRun.Instance is { } run && GodotObject.IsInstanceValid(run)
                && Active.TryGetValue(run, out Flight? flight))
                flight.PlayFx(key);
        }
        catch { }
    }

    /// <summary>事件发生时让桌宠冲刺到事件区域（屏幕中央）。</summary>
    internal static void SprintToEvent()
    {
        if (TestMode.IsOn) return;
        try
        {
            if (NRun.Instance is { } run && GodotObject.IsInstanceValid(run)
                && Active.TryGetValue(run, out Flight? flight))
                flight.TriggerSprint();
        }
        catch { }
    }

    private static readonly Dictionary<string, string> FxPaths = new(StringComparer.Ordinal)
    {
        ["gold"] = "ui/reward_screen/reward_icon_money.png",
        ["card"] = "ui/reward_screen/reward_icon_card.png",
        ["upgrade"] = "ui/reward_screen/reward_icon_card_upgrade.png",
        ["remove"] = "ui/reward_screen/reward_icon_card_removal.png",
        ["rare"] = "ui/reward_screen/reward_icon_rare.png"
    };

    private static readonly Dictionary<string, Texture2D?> FxTextures = new(StringComparer.Ordinal);
    private static readonly HashSet<string> FailedFx = new(StringComparer.Ordinal);

    private static Texture2D? LoadFxTexture(string key)
    {
        if (FailedFx.Contains(key)) return null;
        if (FxTextures.TryGetValue(key, out Texture2D? cached)) return cached;
        if (!FxPaths.TryGetValue(key, out string? inner)) { FailedFx.Add(key); return null; }
        try
        {
            string path = MegaCrit.Sts2.Core.Helpers.ImageHelper.GetImagePath(inner);
            Texture2D? texture = ResourceLoader.Load<Texture2D>(path);
            if (texture is null) { FailedFx.Add(key); return null; }
            FxTextures[key] = texture;
            return texture;
        }
        catch (Exception error)
        {
            FailedFx.Add(key);
            GD.PushWarning($"[TonyDuty] Fx {key} unavailable: {error.Message}");
            return null;
        }
    }

    /// <summary>
    /// 作者主动开口问一句，气泡带「是 / 否」两个按钮。返回 false 表示桌宠不在场或已有别的提问。
    /// 超时视为「否」，由调用方决定超时后怎么处理。
    /// </summary>
    internal static bool Ask(string key, Action<bool> onAnswer, float seconds = 12f)
        => EnqueueAsk(new PetAsk(key, null, seconds, onAnswer));

    /// <summary>同 Ask，但问句是动态文本（带牌名等）。</summary>
    internal static bool AskRaw(string text, Action<bool> onAnswer, float seconds = 12f)
        => EnqueueAsk(new PetAsk("author_ask", text, seconds, onAnswer));

    private static bool EnqueueAsk(PetAsk ask)
    {
        if (TestMode.IsOn) return false;
        try
        {
            if (NRun.Instance is { } run && GodotObject.IsInstanceValid(run)
                && Active.TryGetValue(run, out Flight? flight))
                return flight.EnqueueAsk(ask);
        }
        catch { }
        return false;
    }

    internal static void React(TonyExpression expression)
    {
        // Decoration must remain inert in standalone gameplay tests and must not
        // propagate a resource/UI failure into a damage or attack command.
        if (TestMode.IsOn) return;
        try
        {
            if (NRun.Instance is { } run) ReactForOwner(run, expression);
        }
        catch
        {
            FailedExpressions.Add(expression);
        }
    }

    // Both the real run and isolated native hosts use the identical resource/pose path.
    internal static void ReactForOwner(Node owner, TonyExpression expression)
        => ApplyExpressionForOwner(owner, expression, speak: true);

    private static void ApplyExpressionForOwner(Node owner, TonyExpression expression, bool speak)
    {
        if (!GodotObject.IsInstanceValid(owner) || !Active.TryGetValue(owner, out Flight? flight)
            || FailedExpressions.Contains(expression)) return;
        if (!Expressions.TryGetValue(expression, out var appearance))
        {
            string resource = expression == TonyExpression.Laugh
                ? "TonyDuty.TonyLaugh.png" : "TonyDuty.TonyAngry.png";
            appearance = LoadEmbeddedTexture(resource);
            Expressions.Add(expression, appearance);
        }
        flight.React(appearance.Texture, appearance.Region, expression, speak);
    }

    private static (Bitmap Mask, AtlasTexture HitTexture) LoadHitTexture(Texture2D texture, Rect2 region)
    {
        if (HitTextures.TryGetValue(texture, out var cached)) return cached;
        using var image = texture.GetImage();
        using var cropped = image.GetRegion(new Rect2I((Vector2I)region.Position, (Vector2I)region.Size));
        var mask = new Bitmap();
        mask.CreateFromImageAlpha(cropped, 12f / 255f);
        var hitTexture = new AtlasTexture { Atlas = texture, Region = region };
        cached = (mask, hitTexture);
        HitTextures.Add(texture, cached);
        return cached;
    }

    private static (Texture2D Texture, Rect2 Region) FaceAppearance(PetFace face)
    {
        if (face == PetFace.Default || FailedFaces.Contains(face)) return (_texture!, _region);
        if (Faces.TryGetValue(face, out var cached)) return cached;
        try
        {
            var appearance = LoadEmbeddedTexture(PetFaces.ResourceName(face));
            Faces.Add(face, appearance);
            return appearance;
        }
        catch (Exception error)
        {
            FailedFaces.Add(face);
            GD.PushWarning($"[TonyDuty] Face {face} unavailable; using default: {error.Message}");
            return (_texture!, _region);
        }
    }

    private static (ImageTexture Texture, Rect2 Region) LoadEmbeddedTexture(string resourceName)
    {
        using var stream = typeof(TonySprite).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidDataException($"Missing embedded image {resourceName}.");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        using var image = new Image();
        Error error = image.LoadPngFromBuffer(buffer.ToArray());
        if (error != Error.Ok || image.IsEmpty()) throw new InvalidDataException($"PNG decode failed: {error}.");
        image.Convert(Image.Format.Rgba8);
        Rect2I used = VisibleAlphaBounds(image.GetData(), image.GetWidth(), image.GetHeight());
        if (used.Size.X <= 0 || used.Size.Y <= 0) throw new InvalidDataException("The head image is transparent.");
        image.GenerateMipmaps();
        return (ImageTexture.CreateFromImage(image),
            new Rect2(used.Position.X, used.Position.Y, used.Size.X, used.Size.Y));
    }

    private static bool LoadTexture()
    {
        if (_texture is not null) return true;
        if (_loadFailed) return false;
        try
        {
            (_texture, _region) = LoadEmbeddedTexture(ResourceName);
            return true;
        }
        catch (Exception error)
        {
            _loadFailed = true;
            GD.PushWarning($"[TonyDuty] Tony decoration unavailable: {error.Message}");
            return false;
        }
    }

    // Nearly transparent extraction noise must not set the displayed head width.
    public static Rect2I VisibleAlphaBounds(byte[] rgba, int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height * 4 > rgba.Length)
            throw new ArgumentException("Expected an RGBA8 image buffer.");
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            if (rgba[(y * width + x) * 4 + 3] <= 12) continue;
            left = Math.Min(left, x); right = Math.Max(right, x);
            top = Math.Min(top, y); bottom = Math.Max(bottom, y);
        }
        if (right < left) return new Rect2I();
        left = Math.Max(0, left - 2); top = Math.Max(0, top - 2);
        right = Math.Min(width - 1, right + 2); bottom = Math.Min(height - 1, bottom + 2);
        return new Rect2I(left, top, right - left + 1, bottom - top + 1);
    }

    public static bool Fits(Vector2 center, Vector2 halfSize, Rect2 viewport, IReadOnlyList<Rect2> obstacles)
    {
        Rect2 head = new(center - halfSize, halfSize * 2);
        if (!viewport.Encloses(head)) return false;
        foreach (Rect2 obstacle in obstacles)
            if (head.Intersects(obstacle, includeBorders: true)) return false;
        return true;
    }

    internal static Rect2 ScreenRect(Control control)
    {
        Transform2D transform = control.GetGlobalTransformWithCanvas();
        Vector2 a = transform * Vector2.Zero;
        Vector2 b = transform * new Vector2(control.Size.X, 0);
        Vector2 c = transform * control.Size;
        Vector2 d = transform * new Vector2(0, control.Size.Y);
        Vector2 minimum = a.Min(b).Min(c).Min(d);
        Vector2 maximum = a.Max(b).Max(c).Max(d);
        return new Rect2(minimum, maximum - minimum);
    }

    internal static bool TryObstacleRect(Control control, Viewport viewport, out Rect2 rectangle)
    {
        rectangle = default;
        if (!GodotObject.IsInstanceValid(control) || !control.IsInsideTree()
            || !control.IsVisibleInTree() || control.GetViewport() != viewport
            || control.Size.X <= 0 || control.Size.Y <= 0) return false;

        rectangle = ScreenRect(control);
        if (!rectangle.Position.IsFinite() || !rectangle.Size.IsFinite()) return false;
        rectangle = rectangle.Intersection(viewport.GetVisibleRect());
        float opacity = control.SelfModulate.A;
        for (Node? ancestor = control; ancestor is not null; ancestor = ancestor.GetParent())
        {
            // Map points are scrolling map content, not fixed operation buttons.
            // Their background must be able to pass underneath the floating head.
            if (ancestor is NMapPoint) return false;
            if (ancestor is CanvasLayer) break;
            if (ancestor is CanvasItem item) opacity *= item.Modulate.A;
            if (opacity <= 0.01f) return false;
            if (ancestor != control && ancestor is Control { ClipContents: true } clip)
                rectangle = rectangle.Intersection(ScreenRect(clip));
        }
        return rectangle.Size.X > 0 && rectangle.Size.Y > 0;
    }

    private static Vector2 ClampCenter(Vector2 point, Rect2 bounds, Vector2 half)
        => point.Clamp(bounds.Position + half, bounds.End - half);

    internal static Vector2 RemapCenter(Vector2 point, Rect2 oldBounds, Vector2 oldHalf,
        Rect2 newBounds, Vector2 newHalf)
    {
        Vector2 oldTravel = oldBounds.Size - oldHalf * 2;
        Vector2 relative = point - oldBounds.Position - oldHalf;
        Vector2 fraction = new(
            oldTravel.X > 0 ? Math.Clamp(relative.X / oldTravel.X, 0, 1) : 0.5f,
            oldTravel.Y > 0 ? Math.Clamp(relative.Y / oldTravel.Y, 0, 1) : 0.5f);
        return ClampCenter(newBounds.Position + newHalf + (newBounds.Size - newHalf * 2) * fraction,
            newBounds, newHalf);
    }

    private sealed class Flight : IDisposable
    {
        private const float Width = 160f;
        private const float Speed = 28f;
        private readonly Node _owner;
        private readonly Sprite2D _head;
        private readonly TextureButton _hit;
        private readonly PetMotion _motion = new();
        private readonly PetAudio _audio;
        private PetSpeechBubble? _speech;
        private Label? _favorLabel;
        private int _favorShown = int.MinValue;
        private string _favorTierText = string.Empty;
        private string _favorTooltipText = string.Empty;
        private PetJokeDeck? _jokes;
        private bool _jokeInProgress;
        private bool _jokeOfferSoundPending;
        private float _jokeOfferRemaining = NextJokeDelay();
        private readonly Queue<PetAsk> _askQueue = new();
        private PetAsk? _pendingAsk;
        private bool _askShowing;
        private string? _pendingRawSpeech;
        private float _pendingRawSeconds = 6f;
        private string? _pendingSpeech;
        private float _idleRemaining = NextIdleDelay();
        private float _idleSpeechRemaining = NextIdleSpeechDelay();
        private readonly Texture2D _defaultTexture;
        private readonly Rect2 _defaultRegion;
        private Rect2 _region;
        private long _expressionExpiresAt;
        private readonly HashSet<Control> _controls = new();
        private readonly List<Rect2> _obstacles = new();
        private readonly List<Rect2> _speechObstacles = new();
        private SceneTree? _tree;
        private Vector2 _position;
        private Rect2 _lastBounds;
        private Vector2 _lastHalf;
        private float _heading = Random.Shared.NextSingle() * Mathf.Tau;
        private double _time;
        private bool _positioned;
        private bool _fallAnchored;
        private bool _disposed;
        private bool _sprintActive;
        private Vector2 _sprintTarget;
        private DutyPhase _lastPhase = DutyPhase.OffDuty;
        private float _uiScale = 1f;
        private Window? _window;
        private bool _windowFocused = true;
        private bool _inputEnabled;
        private Vector2 _lastPointer;
        private bool IsFloorDrop => _motion.Falling || _motion.WobbleRemaining > 0;
        internal bool Speaking;
        internal CanvasLayer Layer { get; }

        internal Flight(Node owner, Texture2D texture, Rect2 region)
        {
            _owner = owner;
            _region = region;
            _defaultTexture = texture;
            _defaultRegion = region;
            Layer = new CanvasLayer
            {
                Name = LayerName, Layer = 1, FollowViewportEnabled = false,
                Transform = Transform2D.Identity
            };
            _head = new Sprite2D
            {
                Name = "TonyHead", Texture = texture, Centered = true,
                RegionEnabled = true, RegionRect = region, Visible = false,
                TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
                ProcessMode = Node.ProcessModeEnum.Inherit
            };
            _hit = new TextureButton
            {
                Name = "TonyHitArea", FocusMode = Control.FocusModeEnum.None,
                ButtonMask = MouseButtonMask.Left, IgnoreTextureSize = true,
                StretchMode = TextureButton.StretchModeEnum.Scale,
                MouseFilter = Control.MouseFilterEnum.Pass,
                SelfModulate = new Color(1, 1, 1, 0), Visible = false
            };
            _head.AddChild(_hit);
            SetHitAppearance(texture, region);
            Layer.AddChild(_head);
            _audio = new PetAudio(Layer);
        }

        internal void React(Texture2D texture, Rect2 region, TonyExpression expression, bool speak)
        {
            if (_disposed) return;
            _motion.React(expression);
            SetAppearance(texture, region);
            _expressionExpiresAt = System.Environment.TickCount64 + 1500;
            ResetIdleDelays();
            if (speak) Say(expression == TonyExpression.Laugh ? PetSpeech.Hurt : PetSpeech.FullBlock);
        }

        private static float NextIdleDelay() => 1f + Random.Shared.NextSingle();
        private static float NextIdleSpeechDelay()
        {
            // 降低待机台词频率：基础 18–32 秒，再按设置里的「台词频率」缩放。
            float baseDelay = 18f + Random.Shared.NextSingle() * 14f;
            int pct = Math.Clamp(TonySettings.SpeechPercent, 0, 100);
            if (pct <= 0) return float.PositiveInfinity;
            return baseDelay * 100f / pct;
        }
        private static float NextJokeDelay() => 10f + Random.Shared.NextSingle() * 10f;
        private static float NextRestDelay()
        {
            int min = Math.Clamp(TonySettings.PetRestMinSeconds, 1, 20);
            int max = Math.Clamp(TonySettings.PetRestMaxSeconds, min, 25);
            return min + Random.Shared.NextSingle() * (max - min);
        }

        private void ResetIdleDelays()
        {
            _idleRemaining = NextIdleDelay();
            _idleSpeechRemaining = NextIdleSpeechDelay();
        }

        /// <summary>事件/台词发生时：短暂冲刺到事件区域（屏幕中央或目标点）。</summary>
        internal void TriggerSprint()
        {
            if (!TonySettings.EventSprint) return;
            if (!_positioned || !_head.Visible) return;
            _motion.BeginSprint();
            _sprintTarget = ChooseSprintTarget();
            _sprintActive = true;
            // 冲刺时不要被停驻计时卡住。
            _moveClock = 0f;
        }

        private Vector2 ChooseSprintTarget()
        {
            // 优先屏幕中央（事件是「作者要改东西」的主场），找不到就朝当前方向。
            Vector2 center = _lastBounds.GetCenter();
            if (FitsLayout(center, _lastHalf, _lastBounds)) return center;
            if (FindFreePoint(_lastBounds, _lastHalf, center, out Vector2 found)) return found;
            return _position;
        }

        private void AdvanceSprint(float delta, Rect2 bounds, Vector2 half)
        {
            if (!_sprintActive || !_motion.Sprinting) { _sprintActive = false; return; }
            Vector2 to = _sprintTarget - _position;
            if (to.LengthSquared() < 4f || delta <= 0) return;
            Vector2 next = _position + to.Normalized() * (520f * _uiScale * delta);
            if (next.DistanceTo(_sprintTarget) < 6f * _uiScale) next = _sprintTarget;
            if (Fits(next, half, bounds, _obstacles)) _position = next;
        }
        private double _lastInteractSayMs;
        private void Say(string key, bool force = false)
        {
            try
            {
                // 主动提问的气泡带按钮，不能被普通台词顶掉。
                if (_askShowing) return;
                // 普通互动（点击/拖拽/落地/连点）共用 1.2 秒短冷却，避免连点刷屏；
                // 强制台词与事件反馈仍可直通。
                if (!force)
                {
                    double now = System.Environment.TickCount64;
                    if (now - _lastInteractSayMs < 1200) return;
                    _lastInteractSayMs = now;
                }
                InterruptJoke();
                _speech?.Show(key);
            }
            catch (Exception error) { DisableSpeech(error); }
        }

        private void InterruptJoke()
        {
            _jokeOfferSoundPending = false;
            if (!_jokeInProgress) return;
            _jokeInProgress = false;
            _jokeOfferRemaining = NextJokeDelay();
            if (_speech is { IsJoke: true } or { IsOffer: true }) _speech.Hide();
        }

        private void BeginJokeOffer()
        {
            if (_disposed || _jokes is null || _speech is null || _speech.IsActive) return;
            _jokeInProgress = _speech.ShowOffer(10f);
            _jokeOfferSoundPending = _jokeInProgress;
            PlayJokeOfferSoundIfVisible();
        }

        private void PlayJokeOfferSoundIfVisible()
        {
            if (!_jokeOfferSoundPending) return;
            if (_speech is not { IsOffer: true })
            {
                _jokeOfferSoundPending = false;
                return;
            }
            // A crowded layout can defer the bubble. Wait for its first visible
            // frame and consume once, including if the optional sound cannot play.
            if (!_head.Visible || !_windowFocused || !_speech.IsVisible) return;
            _jokeOfferSoundPending = false;
            _audio.Play(PetSound.Ice);
        }

        private void OnJokeChoice(bool accepted)
        {
            if (_disposed || _speech is null) return;
            if (_askShowing)
            {
                // 作者的主动提问优先：气泡按钮和笑话共用同一对按钮。
                _askShowing = false;
                PetAsk? ask = _pendingAsk;
                _pendingAsk = null;
                try { ask?.OnAnswer?.Invoke(accepted); }
                catch { }
                return;
            }
            if (!_jokeInProgress || _jokes is null) return;
            _jokeOfferSoundPending = false;
            try
            {
                if (accepted)
                {
                    PetJoke joke = _jokes.Next();
                    // Read time counts visible text, not the source's paragraph whitespace.
                    float seconds = Math.Clamp(3f + joke.Text.Count(c => !char.IsWhiteSpace(c)) / 6f, 10f, 40f);
                    _speech.ShowJoke(joke, seconds);
                }
                else _speech.Show(PetSpeech.JokeDeclined);
            }
            catch (Exception error) { DisableSpeech(error); }
        }

        private void AdvanceJokes(float delta)
        {
            if (_speech is null || _jokes is null) return;
            if (_jokeInProgress)
            {
                if (_speech.IsActive) return;
                // Start the gap after the full joke or refusal has finished.
                _jokeInProgress = false;
                _jokeOfferRemaining = NextJokeDelay();
                return;
            }
            if (!float.IsFinite(delta) || delta <= 0 || Speaking || !_windowFocused
                || !CanAdvanceJokeClock()) return;
            // Card resolution and enemy turns count toward the gap. Once due,
            // keep it at zero until the player and pet are free to show the offer.
            _jokeOfferRemaining = Math.Max(0, _jokeOfferRemaining - delta);
            if (_jokeOfferRemaining <= 0 && _head.Visible && !_motion.PointerDown
                && !IsFloorDrop && _motion.Expression is null && _motion.FleeRemaining <= 0
                && _pendingSpeech is null && !_speech.IsActive && CanIdleSpeak())
                BeginJokeOffer();
        }

        internal void QueueSpeech(string key)
        {
            if (_disposed) return;
            _pendingSpeech = key;
            TriggerSprint();
        }

        internal void QueueRawSpeech(string text, float seconds)
        {
            if (_disposed || string.IsNullOrWhiteSpace(text)) return;
            _pendingRawSpeech = text;
            _pendingRawSeconds = seconds;
            TriggerSprint();
        }

        // ── 小特效：游戏自带图标的短促弹跳 ─────────────────────
        private const float FxLife = 1.1f;

        private readonly List<FxItem> _fxItems = new();

        private sealed class FxItem
        {
            internal Sprite2D Node = null!;
            internal Vector2 Origin;
            internal float BaseScale;
            internal float Age;
        }

        internal void PlayFx(string key)
        {
            if (_disposed) return;
            try
            {
                Texture2D? texture = LoadFxTexture(key);
                if (texture is null) return;
                float width = Math.Max(1f, texture.GetWidth());
                float baseScale = 42f * _uiScale / width;
                var sprite = new Sprite2D
                {
                    Name = "TonyFx",
                    Texture = texture,
                    Centered = true,
                    Visible = false,
                    TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
                    Position = _head.Position + new Vector2(34f, -48f) * _uiScale,
                    Scale = Vector2.One * baseScale
                };
                Layer.AddChild(sprite);
                _fxItems.Add(new FxItem
                {
                    Node = sprite,
                    Origin = sprite.Position,
                    BaseScale = baseScale,
                    Age = 0f
                });
                // 超过 8 枚时先把最早的清掉，避免连点时堆一屏。
                while (_fxItems.Count > 8)
                {
                    FxItem oldest = _fxItems[0];
                    if (GodotObject.IsInstanceValid(oldest.Node)) oldest.Node.QueueFree();
                    _fxItems.RemoveAt(0);
                }
            }
            catch { }
        }

        private void AdvanceFx(float delta)
        {
            for (int i = _fxItems.Count - 1; i >= 0; i--)
            {
                FxItem item = _fxItems[i];
                if (!GodotObject.IsInstanceValid(item.Node))
                {
                    _fxItems.RemoveAt(i);
                    continue;
                }
                item.Age += delta;
                float t = item.Age / FxLife;
                if (t >= 1f)
                {
                    item.Node.QueueFree();
                    _fxItems.RemoveAt(i);
                    continue;
                }
                float ease = 1f - (1f - t) * (1f - t);
                item.Node.Position = item.Origin + new Vector2(0f, -46f * _uiScale * ease);
                item.Node.Modulate = new Color(1f, 1f, 1f, 1f - t * t);
                item.Node.Scale = Vector2.One * item.BaseScale * (1f + 0.25f * (1f - ease));
                item.Node.Visible = _head.Visible;
            }
        }

        internal bool EnqueueAsk(PetAsk ask)
        {
            if (_disposed) return false;
            _askQueue.Enqueue(ask);
            TriggerSprint();
            return true;
        }

        /// <summary>旧的独立二选一事件已并入事件池，这里不再单独计时。</summary>
        private void AdvanceEvent(float delta) { }

        /// <summary>作者主动提问：等桌宠空闲时弹气泡；超时按「否」回调。</summary>
        private void AdvanceAsk()
        {
            if (_speech is null) return;
            if (_askShowing)
            {
                if (_speech.IsActive) return;
                _askShowing = false;
                PetAsk? expired = _pendingAsk;
                _pendingAsk = null;
                try { expired?.OnAnswer?.Invoke(false); }
                catch { }
                return;
            }
            if (_pendingAsk is null)
            {
                if (_askQueue.Count == 0) return;
                _pendingAsk = _askQueue.Dequeue();
            }
            if (_pendingAsk is not { } ask) return;
            if (!_windowFocused || Speaking || _motion.PointerDown || IsFloorDrop
                || _motion.Expression is not null || _motion.FleeRemaining > 0
                || _pendingSpeech is not null || _speech.IsActive || !_head.Visible) return;
            bool shown = ask.RawText is not null
                ? _speech.ShowOfferRaw(ask.Key, ask.RawText, ask.Seconds, PetSpeech.Yes, PetSpeech.No)
                : _speech.ShowOffer(ask.Key, ask.Seconds, PetSpeech.Yes, PetSpeech.No);
            if (shown) _askShowing = true;
        }

        private void DisableSpeech(Exception error)
        {
            _jokeInProgress = false;
            _jokeOfferSoundPending = false;
            _speech?.Dispose();
            _speech = null;
            GD.PushWarning($"[TonyDuty] Speech unavailable; pet remains active: {error.Message}");
        }

        private bool CanAdvanceJokeClock()
        {
            if (_owner is not NRun run || NMapScreen.Instance?.IsOpen == true
                || run.CombatRoom?.IsVisibleInTree() != true
                || run.GlobalUi?.Overlays?.ScreenCount is > 0) return false;
            var combat = CombatManager.Instance;
            return combat.IsInProgress && !combat.IsOverOrEnding && !combat.IsPaused
                && RunManager.Instance.ActionExecutor is { IsPaused: false }
                && NPlayerHand.Instance is { IsInCardSelection: false };
        }

        private bool CanIdleSpeak()
        {
            if (!CanAdvanceJokeClock()) return false;
            var combat = CombatManager.Instance;
            return !combat.PlayerActionsDisabled
                && LocalContext.GetMe(combat.DebugOnlyGetState())?.PlayerCombatState?.Phase == PlayerTurnPhase.Play
                && RunManager.Instance.ActionExecutor is { IsPaused: false, IsRunning: false }
                && NPlayerHand.Instance is { InCardPlay: false, IsInCardSelection: false };
        }

        /// <summary>走一段停一段：停驻 3–8 秒（可设置），期间不随机漂移。</summary>
        private void AdvanceMovementRhythm(float delta, bool inCombat)
        {
            if (!float.IsFinite(delta) || delta <= 0) return;
            if (_motion.Sprinting || _motion.PointerDown || _motion.Falling || IsFloorDrop
                || _motion.FleeRemaining > 0 || _motion.WobbleRemaining > 0) return;
            // 事件/点击/表情期间不打断，等它结束再算走停节奏。
            if (_motion.Expression is not null) return;
            if (TonySettings.PetRestPercent <= 0)
            {
                // 「桌宠停驻」调到最低：一直待在原地，不随机移动。
                if (!_infiniteRest) { _infiniteRest = true; RestFor(float.MaxValue); }
                return;
            }
            if (_infiniteRest)
            {
                // 用户把停驻调回去了，解除无限停驻。
                _infiniteRest = false;
                _moveClock = 0f;
                _motion.EndRest();
            }
            if (_motion.Resting)
            {
                if (!IsRestingStill()) _motion.EndRest();
                return;
            }
            if (TonySettings.PetRestPercent >= 100)
            {
                // 不设停驻：一直走。
                _moveClock = 0f;
                return;
            }
            _moveClock += delta;
            float walkWindow = 5f * TonySettings.PetRestPercent / 100f;
            if (_moveClock < walkWindow) return;
            _moveClock = 0f;
            RestFor(NextRestDelay());
        }

        private bool _infiniteRest;

        private void RestFor(float seconds)
        {
            if (seconds <= 0f || !float.IsFinite(seconds)) return;
            _motion.BeginRest(seconds);
        }

        private bool IsRestingStill() => !_motion.Sprinting && !_motion.PointerDown && !_motion.Falling
            && !IsFloorDrop && _motion.FleeRemaining <= 0 && _motion.Expression is null;

        private float _moveClock;

        private void AdvanceIdle(float delta)
        {
            if (!float.IsFinite(delta) || delta <= 0 || _motion.PointerDown || _motion.Falling
                || _motion.Expression is not null || _motion.WobbleRemaining > 0 || _motion.FleeRemaining > 0) return;
            _idleRemaining -= delta;
            _idleSpeechRemaining -= delta;
            if (_idleSpeechRemaining <= 0)
            {
                _idleSpeechRemaining = NextIdleSpeechDelay();
                bool inCombat = CombatManager.Instance is { IsInProgress: true };
                if (!_jokeInProgress && _speech?.IsActive != true && CanIdleSpeak())
                    SpeechDirector.SayRandom("idle", SpeechScenes.IdlePool(DutyState.IsOnDuty, inCombat, FavorState.Tier));
            }
            if (_idleRemaining > 0 || !_motion.CanIdle) return;
            if (!_motion.StartIdle((PetIdleAction)Random.Shared.Next(3))) return;
            _idleRemaining = NextIdleDelay();
        }

        private void MovePointer(Vector2 pointer)
        {
            bool wasDragging = _motion.Dragged;
            _motion.Move(pointer, _uiScale);
            if (!wasDragging && _motion.Dragged)
            {
                // 拖拽反馈：惊讶/嫌弃表情由 PetFaces 根据 PointerDown+Dragged 自动切，这里补台词。
                Say(DutyState.IsOnDuty ? PetSpeech.DragSurprise : PetSpeech.DragDisdain);
            }
        }

        private void OnGuiInput(InputEvent input)
        {
            if (_disposed || !_inputEnabled || !_head.IsVisibleInTree()) return;
            try
            {
                // GUI events are local to the native Control, including its inherited
                // scale/rotation. This maps them back to the viewport's logical pixels.
                // Physical desktop coordinates and the viewport final transform must
                // not be applied a second time (especially on high-DPI windows).
                if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
                {
                    _lastPointer = _hit.GetGlobalTransformWithCanvas() * button.Position;
                    if (button.Pressed)
                    {
                        // Grab the displayed center, including an idle bounce or
                        // landing offset, so pressing does not snap the pet first.
                        _position = _head.Position;
                        _fallAnchored = false;
                        _motion.Press(_lastPointer, _position);
                        InterruptJoke();
                        ResetIdleDelays();
                        _hit.AcceptEvent();
                    }
                    else if (_motion.PointerDown)
                    {
                        MovePointer(_lastPointer);
                        if (_motion.Dragged)
                            _position = ClampCenter(_motion.DragTarget, _lastBounds, _lastHalf);
                        bool dragged = _motion.Dragged;
                        bool flee = _motion.Release(System.Environment.TickCount64);
                        ResetIdleDelays();
                        if (dragged)
                        {
                            // 松手：惊讶转嫌弃 + 落地回弹（落地时再说一句）。
                            Say(DutyState.IsOnDuty ? PetSpeech.DragDisdain : PetSpeech.DragSurprise);
                        }
                        else if (flee)
                        {
                            // 三连点：逃跑 + 生气脸 + 台词 + 大象音效。
                            ApplyExpressionForOwner(_owner, TonyExpression.Angry, speak: false);
                            Say(PetSpeech.TriplePokeFlee, force: true);
                            _audio.Play(PetSound.Elephant);
                        }
                        else
                        {
                            Say(DutyState.ClickSpeechKey, force: true);
                            _audio.Play(PetSound.Spring);
                        }
                        _hit.AcceptEvent();
                    }
                }
                else if (input is InputEventMouseMotion motion && _motion.PointerDown)
                {
                    _lastPointer = _hit.GetGlobalTransformWithCanvas() * motion.Position;
                    // Event state is authoritative; no global Input polling is needed
                    // and a missed OS release cannot leave a permanent drag behind.
                    if ((motion.ButtonMask & MouseButtonMask.Left) == 0)
                        CancelPointer();
                    else
                        MovePointer(_lastPointer);
                    _hit.AcceptEvent();
                }
            }
            catch (Exception error)
            {
                CancelPointer();
                GD.PushWarning($"[TonyDuty] Pet input cancelled: {error.Message}");
            }
        }

        private void CancelPointer()
        {
            RestoreUnanchoredPosition();
            _motion.CancelPointer();
            _inputEnabled = false;
            // Hiding a Control releases native GUI mouse focus. This only affects
            // the pet's own hit area, never global card/UI drag or keyboard focus.
            _hit.Visible = false;
            _hit.SetPressedNoSignal(false);
        }

        private void RestoreUnanchoredPosition()
        {
            if (!_fallAnchored) return;
            // The floor pose anchors its visible feet inside a larger collision
            // envelope. Resume grabs/drifting from the actual displayed center.
            _position = _head.Position;
            _fallAnchored = false;
        }

        private Vector2 FallVisualOffset(Vector2 half)
        {
            Vector2 imageHalf = _region.Size * _head.Scale * 0.5f;
            float visibleHalfY = imageHalf.Y * MathF.Abs(MathF.Cos(_motion.Rotation))
                + imageHalf.X * MathF.Abs(MathF.Sin(_motion.Rotation));
            return new Vector2(0, Math.Max(0, half.Y - visibleHalfY));
        }

        private void OnWindowFocusExited()
        {
            _windowFocused = false;
            InterruptJoke();
            CancelPointer();
        }

        private void OnWindowFocusEntered() => _windowFocused = true;

        private void HideVisuals()
        {
            CancelPointer();
            InterruptJoke();
            _speech?.Hide();
            _head.Visible = false;
            foreach (FxItem item in _fxItems)
                if (GodotObject.IsInstanceValid(item.Node)) item.Node.Visible = false;
        }

        private void RefreshFace()
        {
            // Existing combat and triple-poke reactions retain their priority.
            // Cosmetic expressions never enter the reaction/motion state machine.
            if (_motion.Expression is { } reaction && Expressions.TryGetValue(reaction, out var active))
            {
                SetAppearance(active.Texture, active.Region);
                RefreshFavorLabel();
                return;
            }
            // 休假时就是一张不想理你的脸；上班时表情才照常轮换。
            PetFace face = DutyState.IsOnDuty ? PetFaces.Choose(_motion) : PetFace.Pout;
            var appearance = FaceAppearance(face);
            SetAppearance(appearance.Texture, appearance.Region);
            RefreshFavorLabel();
        }

        /// <summary>他脑袋边上那个小标签：突出关系档位（拉黑/失望/观察/熟识/偏爱），具体数值放进悬停 tooltip。</summary>
        private void RefreshFavorLabel()
        {
            if (_disposed) return;
            try
            {
                if (_favorLabel is null)
                {
                    var font = FontManager.GetSubstituteFont("zhs", FontType.Regular);
                    if (font is null) return;
                    var label = new Label
                    {
                        Name = "TonyFavorLabel", Visible = false,
                        MouseFilter = Control.MouseFilterEnum.Pass,
                        FocusMode = Control.FocusModeEnum.None,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    label.AddThemeFontOverride("font", font);
                    label.AddThemeFontSizeOverride("font_size", 20);
                    label.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.85f));
                    label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.85f));
                    label.AddThemeConstantOverride("outline_size", 6);
                    Layer.AddChild(label);
                    _favorLabel = label;
                }
                int value = FavorState.Value;
                FavorTier tier = FavorState.Tier;
                string tierText = FavorState.TierNameOf(tier);
                if (value != _favorShown || tierText != _favorTierText)
                {
                    _favorShown = value;
                    _favorTierText = tierText;
                    _favorLabel.Text = TonySettings.ShowTier ? tierText : string.Empty;
                    _favorTooltipText = "好感 " + value + " / 100（" + tierText + "）";
                    _favorLabel.TooltipText = _favorTooltipText;
                    if (_hit != null) _hit.TooltipText = _favorTooltipText;
                    _favorLabel.AddThemeColorOverride("font_color", FavorTierColor(tier));
                }
                bool visible = _head.Visible && TonySettings.ShowTier;
                _favorLabel.Visible = visible;
                if (!visible) return;
                _favorLabel.Position = new Vector2(
                    _head.Position.X + Width * 0.5f - 12f,
                    _head.Position.Y - 16f);
            }
            catch
            {
                // 标签显示失败不影响桌宠本身。
                _favorLabel?.QueueFree();
                _favorLabel = null;
            }
        }

        private static Color FavorTierColor(FavorTier tier) => tier switch
        {
            FavorTier.Blocked => new Color(0.75f, 0.35f, 0.35f),
            FavorTier.Disappointed => new Color(0.85f, 0.6f, 0.4f),
            FavorTier.Observing => new Color(0.95f, 0.92f, 0.8f),
            FavorTier.Familiar => new Color(0.6f, 0.85f, 0.65f),
            _ => new Color(1f, 0.8f, 0.4f)
        };

        private void SetAppearance(Texture2D texture, Rect2 region)
        {
            if (_head.Texture == texture && _region == region) return;
            _region = region;
            _head.Texture = texture;
            _head.RegionRect = region;
            SetHitAppearance(texture, region);
            // Preserve the same alpha-based width immediately, before the next
            // normal layout tick updates viewport scale and obstacle clearance.
            _head.Scale = Vector2.One * (Width
                * Math.Min(_owner.GetViewport().GetVisibleRect().Size.X / 1920f,
                    _owner.GetViewport().GetVisibleRect().Size.Y / 1080f) / region.Size.X) * _motion.PoseScale;
        }

        private void SetHitAppearance(Texture2D texture, Rect2 region)
        {
            var hit = LoadHitTexture(texture, region);
            _hit.TextureNormal = hit.HitTexture;
            _hit.TextureClickMask = hit.Mask;
            _hit.Position = -region.Size * 0.5f;
            _hit.Size = region.Size;
        }

        internal void Start()
        {
            _owner.AddChild(Layer);
            try
            {
                _speech = PetSpeechBubble.Create(Layer);
                _speech.JokeChoice += OnJokeChoice;
            }
            catch (Exception error) { DisableSpeech(error); }
            try { if (_speech is not null) _jokes = new PetJokeDeck(PetJokes.Load()); }
            catch (Exception error)
            {
                // A damaged optional catalogue must not suppress ordinary pet reactions.
                GD.PushWarning($"[TonyDuty] Joke catalogue unavailable: {error.Message}");
            }
            _tree = _owner.GetTree();
            _owner.TreeExiting += Dispose;
            Layer.TreeExiting += Dispose;
            _hit.GuiInput += OnGuiInput;
            _window = _owner.GetWindow();
            if (_window is not null)
            {
                _window.FocusExited += OnWindowFocusExited;
                _window.FocusEntered += OnWindowFocusEntered;
            }
            _tree.NodeAdded += Track;
            _tree.NodeRemoved += Untrack;
            var nodes = new Stack<Node>();
            nodes.Push(_tree.Root);
            while (nodes.Count > 0)
            {
                Node node = nodes.Pop();
                Track(node);
                foreach (Node child in node.GetChildren()) nodes.Push(child);
            }
            _tree.ProcessFrame += Tick;
            Tick();
        }

        private void Track(Node node)
        {
            // The pet's own hit area must never push itself around.
            if (node == Layer || Layer.IsAncestorOf(node)) return;
            // NButton is not a Godot BaseButton. Card visuals can extend beyond
            // their hitboxes, so reserve their complete transformed rectangles.
            if (node is Control control && (node is BaseButton or NClickableControl or NCard))
                _controls.Add(control);
        }

        private void Untrack(Node node)
        {
            if (node is Control control) _controls.Remove(control);
        }

        private void ReadObstacles(Viewport viewport, float padding)
        {
            _obstacles.Clear();
            _speechObstacles.Clear();
            foreach (Control control in _controls)
            {
                if (TryObstacleRect(control, viewport, out Rect2 rectangle))
                {
                    _obstacles.Add(rectangle.Grow(padding));
                    // Monster target/intent/health controls can also be tracked
                    // above. Exclude that entire subtree from text-only fallback,
                    // while keeping cards, potions and action buttons protected.
                    if (!IsMonsterControl(control)) _speechObstacles.Add(rectangle.Grow(padding));
                }
            }
            if (_owner is NRun run && NMapScreen.Instance?.IsOpen != true
                && run.GlobalUi?.Overlays?.ScreenCount is not > 0
                && run.CombatRoom is { } room && room.IsVisibleInTree())
            {
                // The head is interactive now, so all visible creature target areas
                // must remain reachable as well as cards and ordinary buttons.
                foreach (var creature in room.CreatureNodes)
                {
                    if (GodotObject.IsInstanceValid(creature) && creature.Hitbox is { } hitbox
                        && TryObstacleRect(hitbox, viewport, out Rect2 rectangle))
                    {
                        _obstacles.Add(rectangle.Grow(padding));
                        if (creature.Entity?.IsMonster != true) _speechObstacles.Add(rectangle.Grow(padding));
                    }
                }
            }
        }

        private static bool IsMonsterControl(Control control)
        {
            for (Node? node = control; node is not null; node = node.GetParent())
                if (node is NCreature creature) return creature.Entity?.IsMonster == true;
            return false;
        }

        private bool FitsLayout(Vector2 center, Vector2 half, Rect2 bounds)
            => Fits(center, half, bounds, _obstacles);

        private bool FindFreePoint(Rect2 bounds, Vector2 half, Vector2 preferred, out Vector2 result)
        {
            Vector2 nearest = default;
            float best = float.PositiveInfinity;
            void Consider(Vector2 candidate)
            {
                candidate = ClampCenter(candidate, bounds, half);
                float distance = preferred.DistanceSquaredTo(candidate);
                if (distance >= best || !FitsLayout(candidate, half, bounds)) return;
                best = distance;
                nearest = candidate;
            }
            Consider(preferred);
            if (best == 0) { result = nearest; return true; }
            // First project to nearby control edges; do not jump a whole grid cell
            // when a small nudge is enough to clear a newly opened button/card.
            foreach (Rect2 obstacle in _obstacles)
            {
                Vector2 low = obstacle.Position - half - Vector2.One * 0.5f;
                Vector2 high = obstacle.End + half + Vector2.One * 0.5f;
                Consider(new Vector2(low.X, preferred.Y));
                Consider(new Vector2(high.X, preferred.Y));
                Consider(new Vector2(preferred.X, low.Y));
                Consider(new Vector2(preferred.X, high.Y));
                Consider(low);
                Consider(high);
                Consider(new Vector2(low.X, high.Y));
                Consider(new Vector2(high.X, low.Y));
            }
            // Fixed limits: a crowded screen must never start an unbounded search.
            for (int y = 0; y <= 10; y++)
            for (int x = 0; x <= 16; x++)
            {
                Vector2 point = bounds.Position + half + (bounds.Size - half * 2)
                    * new Vector2(x / 16f, y / 10f);
                Consider(point);
            }
            result = nearest;
            return float.IsFinite(best);
        }

        private void AdvanceFall(float delta, Rect2 bounds, Vector2 half)
        {
            if (!_motion.Falling || delta <= 0) return;
            // Cards and buttons are input regions, not a physical floor. The
            // cosmetic fall passes over them while its hit area yields input.
            float distance = _motion.FallSpeed * _uiScale * delta;
            float floorY = bounds.End.Y - half.Y;
            _position = new Vector2(_position.X, Math.Min(floorY, _position.Y + distance));
            if (_position.Y >= floorY && _motion.Land())
            {
                ResetIdleDelays();
                _audio.Play(PetSound.MetalPipe);
                Say(PetSpeech.LandBounce);
            }
        }

        private void Tick()
        {
            if (_disposed) return;
            try
            {
                if (_expressionExpiresAt != 0 && System.Environment.TickCount64 >= _expressionExpiresAt)
                {
                    _expressionExpiresAt = 0;
                    _motion.ClearReaction();
                }
                // CanvasLayer does not inherit a CanvasItem parent's visibility.
                if (!_owner.CanProcess()
                    || (_owner is CanvasItem canvasOwner && !canvasOwner.IsVisibleInTree())
                    || NModalContainer.Instance?.OpenModal is not null
                    || NGame.Instance?.Transition?.InTransition == true
                    || NGame.Instance?.TimeoutOverlay?.IsVisibleInTree() == true
                    || (_owner is NRun run &&
                        (run.GlobalUi?.CapstoneContainer?.InUse == true
                        || run.GlobalUi?.TimeoutOverlay?.IsVisibleInTree() == true)))
                {
                    HideVisuals();
                    return;
                }
                Viewport viewport = _owner.GetViewport();
                Rect2 bounds = viewport.GetVisibleRect();
                float determinant = viewport.GetFinalTransform().Determinant();
                if (!float.IsFinite(determinant) || Mathf.IsZeroApprox(determinant)
                    || bounds.Size.X <= 0 || bounds.Size.Y <= 0)
                {
                    HideVisuals();
                    return;
                }
                float uiScale = Math.Min(bounds.Size.X / 1920f, bounds.Size.Y / 1080f);
                _uiScale = uiScale;
                float elapsed = (float)Math.Clamp(_owner.GetProcessDeltaTime(), 0, 10);
                float delta = Math.Min(elapsed, 0.05f);
                if (Speaking) delta = 0;
                _motion.Advance(delta);
                if (_fallAnchored && !_motion.Falling && _motion.WobbleRemaining <= 0)
                    RestoreUnanchoredPosition();
                AdvanceIdle(Speaking ? 0 : elapsed);
                var dutyCombat = CombatManager.Instance;
                bool inCombat = dutyCombat is not null && dutyCombat.IsInProgress;
                DutyState.Tick(!inCombat);
                FavorTracker.Install();
                if (DutyState.Phase != _lastPhase)
                {
                    _lastPhase = DutyState.Phase;
                    Say(DutyState.IsOnDuty ? PetSpeech.OnDutyStart : PetSpeech.OffDutyStart);
                }
                AdvanceMovementRhythm(elapsed, inCombat);
                RefreshFace();
                float baseScale = Width * uiScale / _region.Size.X;
                _head.Scale = _motion.PoseScale * baseScale;
                Vector2 half = _motion.Clearance(_region.Size * baseScale * 0.5f)
                    + _motion.OffsetClearance * uiScale;
                if (_motion.Falling && !_fallAnchored)
                {
                    // Preserve the release center when adopting a foot-anchored
                    // fall. At impact the visible PNG, not empty clearance, hits
                    // the floor; landing squash stays within the reserved box.
                    _position -= FallVisualOffset(half);
                    _fallAnchored = true;
                }
                bounds = bounds.Grow(-10f * uiScale);
                if (_positioned && (bounds != _lastBounds || half != _lastHalf))
                {
                    // A size change invalidates a held pointer's logical offset.
                    // Cancel it before remapping, so releasing after a resize cannot
                    // teleport the head or become a phantom poke.
                    if (bounds != _lastBounds) CancelPointer();
                    _position = bounds != _lastBounds
                        ? RemapCenter(_position, _lastBounds, _lastHalf, bounds, half)
                        : ClampCenter(_position, bounds, half);
                }
                _lastBounds = bounds;
                _lastHalf = half;
                ReadObstacles(viewport, 10f * uiScale);
                if (_motion.PointerDown || IsFloorDrop)
                {
                    // A held pet follows the pointer through UI regions. The
                    // subsequent fall and rebound also ignore visual obstacles.
                    _position = ClampCenter(_position, bounds, half);
                }
                else if (!_positioned || !FitsLayout(_position, half, bounds))
                {
                    Vector2 preferred = _positioned ? _position : bounds.GetCenter();
                    if (!FindFreePoint(bounds, half, preferred, out _position))
                    {
                        HideVisuals();
                        _positioned = false;
                        return;
                    }
                    _positioned = true;
                }

                _time += delta;
                if (_motion.PointerDown)
                {
                    if (_motion.Dragged)
                        _position = ClampCenter(_motion.DragTarget, bounds, half);
                }
                else if (_motion.Falling)
                {
                    AdvanceFall(delta, bounds, half);
                }
                else if (_motion.Sprinting && _sprintActive)
                {
                    AdvanceSprint(delta, bounds, half);
                }
                else if (delta > 0 && _motion.WobbleRemaining <= 0 && !_motion.Resting)
                {
                    bool fleeing = _motion.FleeRemaining > 0;
                    if (fleeing)
                    {
                        // GetMousePosition is viewport-local and respects viewport
                        // stretch. It observes a cursor only during the approved flee.
                        Vector2 pointer = viewport.GetMousePosition();
                        if (pointer.IsFinite()) _lastPointer = pointer;
                        Vector2 away = _position - _lastPointer;
                        if (away.LengthSquared() > 0.001f) _heading = away.Angle();
                    }
                    else _heading += 0.12f * MathF.Sin((float)_time * 0.23f) * delta;
                    // Try the current direction first, then nearby headings. The
                    // small bounded step plus the padded footprint prevents tunneling.
                    // A fleeing pet can turn sideways around a button, but does not
                    // reverse toward the pointer when trapped against the edge.
                    for (int i = 0; i < (fleeing ? 19 : 37); i++)
                    {
                        int turn = (i + 1) / 2 * (i % 2 == 0 ? -1 : 1);
                        float heading = _heading + turn * Mathf.Pi / 18f;
                        Vector2 next = _position + Vector2.FromAngle(heading)
                            * (fleeing ? 240f : Speed) * uiScale * delta;
                        if (!Fits(next, half, bounds, _obstacles)) continue;
                        _position = next;
                        _heading = heading;
                        break;
                    }
                }
                // A floor contact can start the landing squash in this frame;
                // falling reserves its entire footprint before movement.
                _head.Scale = _motion.PoseScale * baseScale;
                _head.Position = _position + _motion.Offset * uiScale
                    + (_fallAnchored ? FallVisualOffset(half) : Vector2.Zero);
                _head.Rotation = _motion.Rotation;
                bool clearOfControls = FitsLayout(_position, half, bounds);
                _head.Visible = _motion.PointerDown || IsFloorDrop
                    ? bounds.Encloses(new Rect2(_position - half, half * 2))
                    : clearOfControls;
                // Preserve native mouse capture for a drag across UI. Once
                // released, the falling pet yields overlapping controls again.
                _inputEnabled = _head.Visible && _windowFocused
                    && (_motion.PointerDown || clearOfControls);
                _hit.Visible = _inputEnabled;
                // The bubble follows the real pose but never inherits rotation or
                // squash. Optional speech failures cannot kill the visual pet.
                try
                {
                    _speech?.Advance(elapsed);
                    if (_head.Visible)
                    {
                        // Selection overlays may still be closing when removal
                        // finishes. Start the bubble lifetime only when visible.
                        if (_pendingSpeech is { } pending)
                        {
                            _pendingSpeech = null;
                            ResetIdleDelays();
                            _speech?.Show(pending);
                        }
                        if (_pendingRawSpeech is { } raw && !_askShowing)
                        {
                            _pendingRawSpeech = null;
                            _speech?.ShowRaw("patch_log", raw, _pendingRawSeconds);
                        }
                        _speech?.UpdateLayout(_head.Position, half, bounds, _obstacles, uiScale, _speechObstacles);
                    }
                    else _speech?.Hide();
                    AdvanceJokes(elapsed);
                    AdvanceEvent(elapsed);
                    AdvanceAsk();
                    AdvanceFx(elapsed);
                    AuthorInterventions.PollCombat();
                    PlayJokeOfferSoundIfVisible();
                }
                catch (Exception error) { DisableSpeech(error); }
            }
            catch (Exception error)
            {
                Dispose();
                GD.PushWarning($"[TonyDuty] Tony decoration stopped: {error.Message}");
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _audio.Dispose();
            _speech?.Dispose();
            _speech = null;
            if (GodotObject.IsInstanceValid(_hit))
            {
                CancelPointer();
                _hit.GuiInput -= OnGuiInput;
            }
            if (_window is not null && GodotObject.IsInstanceValid(_window))
            {
                _window.FocusExited -= OnWindowFocusExited;
                _window.FocusEntered -= OnWindowFocusEntered;
            }
            _window = null;
            if (_tree is not null && GodotObject.IsInstanceValid(_tree))
            {
                _tree.ProcessFrame -= Tick;
                _tree.NodeAdded -= Track;
                _tree.NodeRemoved -= Untrack;
            }
            _tree = null;
            if (GodotObject.IsInstanceValid(_owner)) _owner.TreeExiting -= Dispose;
            if (GodotObject.IsInstanceValid(Layer))
            {
                Layer.TreeExiting -= Dispose;
                if (!Layer.IsQueuedForDeletion()) Layer.QueueFree();
            }
            _controls.Clear();
            _obstacles.Clear();
            _speechObstacles.Clear();
            Active.Remove(_owner);
        }
    }

    [HarmonyPatch(typeof(NRun), nameof(NRun._Ready))]
    private static class RunReadyPatch
    {
        private static void Postfix(NRun __instance) => ScheduleAttach(__instance);
    }
}
