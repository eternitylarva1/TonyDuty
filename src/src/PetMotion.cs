using Godot;

namespace TonyDuty;

internal enum PetIdleAction { Look, Bounce, Spin }

/// <summary>Bounded visual gestures; no gameplay state or gameplay random source.</summary>
internal sealed class PetMotion
{
    internal const float ReactionDuration = 1.5f;
    internal const int PokeWindowMilliseconds = 1000;
    private const float WobbleDuration = 1.05f;
    private const float PokeDuration = 0.8f;
    private readonly Queue<long> _clicks = new(3);
    private Vector2 _pressPointer, _previousPointer, _grabOffset;
    private float _releaseTilt, _heldElapsed, _pokeRemaining, _idleElapsed, _idleDuration;
    private PetIdleAction _idleAction;

    internal bool PointerDown { get; private set; }
    internal bool Dragged { get; private set; }
    internal Vector2 DragTarget { get; private set; }
    internal float DragTilt { get; private set; }
    internal float FleeRemaining { get; private set; }
    internal float WobbleRemaining { get; private set; }
    internal bool Falling { get; private set; }
    internal float FallSpeed { get; private set; }
    internal float FallElapsed { get; private set; }
    internal TonyExpression? Expression { get; private set; }
    internal float ReactionElapsed { get; private set; }
    internal Vector2 Offset { get; private set; }
    internal float Rotation { get; private set; }
    internal Vector2 PoseScale { get; private set; } = Vector2.One;
    internal bool IdleActive => _idleDuration > 0;
    internal bool PokeActive => _pokeRemaining > 0;
    internal bool CanIdle => !PointerDown && !Falling && !IdleActive && WobbleRemaining <= 0
        && _pokeRemaining <= 0 && FleeRemaining <= 0 && Expression is null;

    // ── 停驻 / 冲刺：桌宠的移动节奏 ─────────────────────────────
    private float _restRemaining;
    private float _sprintRemaining;
    private float _sprintTime;
    internal bool Sprinting => _sprintRemaining > 0f;
    internal bool Resting => !PointerDown && !Falling && !Sprinting && FleeRemaining <= 0 && _restRemaining > 0f;
    internal float SprintElapsed => _sprintTime;

    /// <summary>开始停驻若干秒（期间不随机移动）。</summary>
    internal void BeginRest(float seconds)
    {
        if (!float.IsFinite(seconds) || seconds <= 0f) return;
        _restRemaining = seconds;
        UpdatePose();
    }

    internal void EndRest() => _restRemaining = 0f;

    /// <summary>事件冲刺：短时高速移动，结束后自动恢复。</summary>
    internal void BeginSprint(float seconds = 1.1f)
    {
        if (!float.IsFinite(seconds) || seconds <= 0f) return;
        _sprintRemaining = seconds;
        _sprintTime = 0f;
        _restRemaining = 0f;
        UpdatePose();
    }

    internal void EndSprint()
    {
        _sprintRemaining = 0f;
        _sprintTime = 0f;
    }

    internal bool StartIdle(PetIdleAction action)
    {
        if (!CanIdle || !Enum.IsDefined(action)) return false;
        _idleAction = action;
        _idleElapsed = 0;
        _idleDuration = action switch { PetIdleAction.Look => 2.2f, PetIdleAction.Bounce => 1.3f, _ => 1.5f };
        UpdatePose();
        return true;
    }

    internal void Press(Vector2 pointer, Vector2 center)
    {
        if (!pointer.IsFinite() || !center.IsFinite()) return;
        PointerDown = true;
        Dragged = false;
        _pressPointer = _previousPointer = pointer;
        _grabOffset = center - pointer;
        DragTarget = center;
        DragTilt = _heldElapsed = 0;
        WobbleRemaining = FleeRemaining = _pokeRemaining = _idleDuration = 0;
        Falling = false;
        FallSpeed = FallElapsed = 0;
        _restRemaining = 0f;
        _sprintRemaining = 0f;
        _sprintTime = 0f;
        UpdatePose();
    }

    internal void Move(Vector2 pointer, float uiScale)
    {
        if (!PointerDown || !pointer.IsFinite() || !float.IsFinite(uiScale) || uiScale <= 0) return;
        if (pointer.DistanceSquaredTo(_pressPointer) >= 16f * uiScale * uiScale)
        {
            Dragged = true;
            _clicks.Clear();
        }
        if (Dragged)
        {
            DragTarget = pointer + _grabOffset;
            float displacement = (pointer.X - _previousPointer.X) / uiScale;
            DragTilt = Math.Clamp(DragTilt + displacement * 0.016f, -0.48f, 0.48f);
        }
        _previousPointer = pointer;
        UpdatePose();
    }

    // Only completed clicks count. A drag clears the sequence.
    internal bool Release(long now)
    {
        if (!PointerDown) return false;
        PointerDown = false;
        if (Dragged)
        {
            _releaseTilt = MathF.CopySign(Math.Max(MathF.Abs(DragTilt), 0.27f), DragTilt);
            // The host moves the head toward the screen floor. Rebound and its
            // impact sound start only after the host confirms actual contact.
            Falling = true;
            FallSpeed = 120f;
            FallElapsed = 0;
            WobbleRemaining = 0;
            _clicks.Clear();
            UpdatePose();
            return false;
        }
        _pokeRemaining = PokeDuration;
        while (_clicks.Count > 0 && (now < _clicks.Peek() || now - _clicks.Peek() > PokeWindowMilliseconds))
            _clicks.Dequeue();
        _clicks.Enqueue(now);
        if (_clicks.Count < 3) { UpdatePose(); return false; }
        _clicks.Clear();
        _pokeRemaining = 0;
        FleeRemaining = ReactionDuration;
        _sprintRemaining = 0f;
        _sprintTime = 0f;
        UpdatePose();
        return true;
    }

    internal bool Land()
    {
        if (!Falling) return false;
        Falling = false;
        FallSpeed = FallElapsed = 0;
        WobbleRemaining = WobbleDuration;
        UpdatePose();
        return true;
    }

    internal void CancelFall()
    {
        Falling = false;
        FallSpeed = FallElapsed = 0;
        UpdatePose();
    }

    internal void React(TonyExpression expression)
    {
        Expression = expression;
        ReactionElapsed = 0;
        _idleDuration = 0;
        UpdatePose();
    }

    internal void ClearReaction()
    {
        Expression = null;
        ReactionElapsed = 0;
        UpdatePose();
    }

    internal void CancelPointer()
    {
        PointerDown = Dragged = false;
        DragTilt = _heldElapsed = 0;
        WobbleRemaining = FleeRemaining = _pokeRemaining = _idleDuration = 0;
        Falling = false;
        FallSpeed = FallElapsed = 0;
        _clicks.Clear();
        _restRemaining = 0f;
        _sprintRemaining = 0f;
        _sprintTime = 0f;
        UpdatePose();
    }

    internal void Advance(float delta)
    {
        if (!float.IsFinite(delta) || delta <= 0) return;
        FleeRemaining = Math.Max(0, FleeRemaining - delta);
        WobbleRemaining = Math.Max(0, WobbleRemaining - delta);
        _pokeRemaining = Math.Max(0, _pokeRemaining - delta);
        _restRemaining = Math.Max(0, _restRemaining - delta);
        if (_sprintRemaining > 0f)
        {
            _sprintRemaining = Math.Max(0f, _sprintRemaining - delta);
            _sprintTime += delta;
        }
        if (Falling)
        {
            FallElapsed += delta;
            FallSpeed = Math.Min(1800f, FallSpeed + 2200f * delta);
        }
        if (PointerDown)
        {
            _heldElapsed += delta;
            DragTilt *= MathF.Exp(-delta * 3f);
        }
        if (IdleActive)
        {
            _idleElapsed += delta;
            if (_idleElapsed >= _idleDuration) _idleDuration = 0;
        }
        if (Expression is not null)
        {
            ReactionElapsed += delta;
            if (ReactionElapsed >= ReactionDuration) Expression = null;
        }
        UpdatePose();
    }

    // Reserve one conservative footprint per action; do not jitter layout each frame.
    internal Vector2 Clearance(Vector2 imageHalf)
    {
        Vector2 scale;
        float angle;
        if (PointerDown) { scale = new(1.15f, 1.28f); angle = 0.63f; }
        else if (Falling || WobbleRemaining > 0) { scale = new(1.22f, 1.22f); angle = 0.48f; }
        else if (_pokeRemaining > 0) { scale = new(1.2f, 1.2f); angle = 0.16f; }
        else if (Expression == TonyExpression.Laugh) { scale = Vector2.One; angle = Mathf.Pi / 30f; }
        else if (Expression == TonyExpression.Angry) { scale = Vector2.One; angle = Mathf.Pi / 45f; }
        else if (IdleActive)
        {
            scale = _idleAction == PetIdleAction.Bounce ? new(1.18f, 1.18f) : Vector2.One;
            angle = _idleAction == PetIdleAction.Spin ? Mathf.Pi : _idleAction == PetIdleAction.Look ? 0.34f : 0.13f;
        }
        else return imageHalf;
        Vector2 half = imageHalf * scale;
        float radius = half.Length();
        float x = angle >= MathF.Atan2(half.Y, half.X) ? radius
            : half.X * MathF.Cos(angle) + half.Y * MathF.Sin(angle);
        float y = angle >= MathF.Atan2(half.X, half.Y) ? radius
            : half.Y * MathF.Cos(angle) + half.X * MathF.Sin(angle);
        return new Vector2(x, y).Max(imageHalf);
    }

    internal Vector2 OffsetClearance => PointerDown ? new Vector2(6, 2)
        : Falling || WobbleRemaining > 0 ? new Vector2(0, 10)
        : _pokeRemaining > 0 ? new Vector2(0, 16)
        : Expression == TonyExpression.Laugh ? new Vector2(0, 14)
        : Expression == TonyExpression.Angry ? new Vector2(5, 0)
        : IdleActive && _idleAction == PetIdleAction.Bounce ? new Vector2(0, 36)
        : IdleActive && _idleAction == PetIdleAction.Look ? new Vector2(8, 0) : Vector2.Zero;

    private void UpdatePose()
    {
        Offset = Vector2.Zero;
        Rotation = 0;
        PoseScale = Vector2.One;
        if (PointerDown)
        {
            if (!Dragged) { PoseScale = new(1.14f, 0.84f); return; }
            float struggle = MathF.Sin(_heldElapsed * 19f);
            Rotation = DragTilt + struggle * 0.14f;
            PoseScale = new(0.86f + MathF.Sin(_heldElapsed * 14f) * 0.035f,
                1.23f + MathF.Sin(_heldElapsed * 14f) * 0.04f);
            Offset = new Vector2(struggle * 6f, MathF.Sin(_heldElapsed * 13f) * 2f);
            return;
        }
        if (_sprintRemaining > 0f)
        {
            // 冲刺时身体前倾 + 轻微抖动，速度感靠这个。
            float t = Math.Clamp(_sprintTime / 1.1f, 0f, 1f);
            float shake = MathF.Sin(_sprintTime * 26f) * 0.10f;
            Rotation = shake;
            PoseScale = new(1f + 0.08f * (1f - t), 1f - 0.05f * (1f - t));
            Offset = new Vector2(MathF.Sin(_sprintTime * 34f) * 4f, -MathF.Abs(MathF.Sin(_sprintTime * 30f)) * 6f * (1f - t));
            return;
        }
        if (Falling)
        {
            Rotation = _releaseTilt * 0.5f;
            return;
        }
        if (WobbleRemaining > 0)
        {
            float elapsed = WobbleDuration - WobbleRemaining;
            float decay = WobbleRemaining / WobbleDuration * MathF.Exp(-elapsed * 1.6f);
            float wave = MathF.Cos(elapsed * 18f) * decay;
            Rotation = _releaseTilt * wave;
            PoseScale = new(1 + wave * 0.2f, 1 - wave * 0.2f);
            Offset = new Vector2(0, -MathF.Abs(MathF.Sin(elapsed * 18f)) * 10f * decay);
            return;
        }
        if (_pokeRemaining > 0)
        {
            float elapsed = PokeDuration - _pokeRemaining;
            float decay = _pokeRemaining / PokeDuration;
            float wave = MathF.Cos(elapsed * 21f) * decay;
            PoseScale = new(1 + wave * 0.19f, 1 - wave * 0.19f);
            Offset = new Vector2(0, -MathF.Abs(MathF.Sin(elapsed * 13f)) * 16f * decay);
            Rotation = MathF.Sin(elapsed * 19f) * 0.16f * decay;
            return;
        }
        if (Expression is not null)
        {
            float fade = Math.Clamp((ReactionDuration - ReactionElapsed) / 0.2f, 0, 1);
            if (Expression == TonyExpression.Laugh)
            {
                Offset = new Vector2(0, -14f * MathF.Abs(MathF.Sin(ReactionElapsed * 18f)) * fade);
                Rotation = MathF.Sin(ReactionElapsed * 12f) * (Mathf.Pi / 30f) * fade;
            }
            else
            {
                Offset = new Vector2(MathF.Sin(ReactionElapsed * 65f) * 5f * fade, 0);
                Rotation = MathF.Sin(ReactionElapsed * 48f) * (Mathf.Pi / 45f) * fade;
            }
            return;
        }
        if (!IdleActive) return;
        float p = Math.Clamp(_idleElapsed / _idleDuration, 0, 1);
        if (_idleAction == PetIdleAction.Look)
        {
            float look = MathF.Sin(p * Mathf.Tau) * MathF.Sin(p * Mathf.Pi);
            Rotation = look * 0.34f;
            Offset = new Vector2(look * 8f, 0);
        }
        else if (_idleAction == PetIdleAction.Bounce)
        {
            float bounce = MathF.Abs(MathF.Sin(p * Mathf.Tau));
            Offset = new Vector2(0, -36f * bounce);
            float squash = MathF.Sin(p * Mathf.Pi) * MathF.Cos(p * Mathf.Tau * 2) * 0.17f;
            PoseScale = new(1 + squash, 1 - squash);
            Rotation = MathF.Sin(p * Mathf.Tau) * 0.13f;
        }
        else
        {
            float smooth = p * p * (3 - 2 * p);
            Rotation = Mathf.Tau * smooth;
        }
    }
}
