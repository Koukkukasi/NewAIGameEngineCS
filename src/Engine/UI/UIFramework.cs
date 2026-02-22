// ═══════════════════════════════════════════════════════════════
// UI Framework — Phase 49
// Retained-mode UI element hierarchy with theming and layout
// ═══════════════════════════════════════════════════════════════

using System.Numerics;

namespace Engine.UI;

// ─────────────────────────────────────────────────
// Anchor & Layout
// ─────────────────────────────────────────────────

public enum UIAnchor
{
    TopLeft, TopCenter, TopRight,
    MiddleLeft, Center, MiddleRight,
    BottomLeft, BottomCenter, BottomRight,
}

public enum UILayoutDirection { Horizontal, Vertical }

// ─────────────────────────────────────────────────
// Base UIElement
// ─────────────────────────────────────────────────

public class UIElement
{
    // Identity
    public string Id { get; set; } = "";
    public string Tag { get; set; } = "";

    // Transform
    public Vector2 Position { get; set; } = Vector2.Zero;       // Relative to anchor
    public Vector2 Size { get; set; } = new(100, 30);
    public UIAnchor Anchor { get; set; } = UIAnchor.TopLeft;
    public Vector2 Pivot { get; set; } = Vector2.Zero;          // 0-1 pivot point
    public float Rotation { get; set; } = 0f;

    // Appearance
    public Vector4 Color { get; set; } = new(1, 1, 1, 1);
    public Vector4 BackgroundColor { get; set; } = new(0, 0, 0, 0);
    public float Opacity { get; set; } = 1f;
    public bool Visible { get; set; } = true;
    public int ZOrder { get; set; } = 0;

    // Layout
    public Vector4 Padding { get; set; } = Vector4.Zero;       // Left, Top, Right, Bottom
    public Vector4 Margin { get; set; } = Vector4.Zero;

    // Hierarchy
    public UIElement? Parent { get; set; }
    public List<UIElement> Children { get; set; } = new();

    // Events
    public Action<UIElement>? OnClick { get; set; }
    public Action<UIElement>? OnHoverEnter { get; set; }
    public Action<UIElement>? OnHoverExit { get; set; }
    public Action<UIElement, Vector2>? OnDrag { get; set; }

    // State
    public bool IsHovered { get; set; } = false;
    public bool IsPressed { get; set; } = false;
    public bool IsEnabled { get; set; } = true;
    public bool IsDirty { get; set; } = true;

    // ─── Hierarchy ───

    public T AddChild<T>(T child) where T : UIElement
    {
        child.Parent = this;
        Children.Add(child);
        IsDirty = true;
        return child;
    }

    public void RemoveChild(UIElement child)
    {
        child.Parent = null;
        Children.Remove(child);
        IsDirty = true;
    }

    public UIElement? FindById(string id)
    {
        if (Id == id) return this;
        foreach (var child in Children)
        {
            var found = child.FindById(id);
            if (found != null) return found;
        }
        return null;
    }

    // ─── Screen Position Calculation ───

    public Vector2 GetScreenPosition(float screenWidth, float screenHeight)
    {
        var anchorOffset = Anchor switch
        {
            UIAnchor.TopLeft => Vector2.Zero,
            UIAnchor.TopCenter => new Vector2(screenWidth * 0.5f, 0),
            UIAnchor.TopRight => new Vector2(screenWidth, 0),
            UIAnchor.MiddleLeft => new Vector2(0, screenHeight * 0.5f),
            UIAnchor.Center => new Vector2(screenWidth * 0.5f, screenHeight * 0.5f),
            UIAnchor.MiddleRight => new Vector2(screenWidth, screenHeight * 0.5f),
            UIAnchor.BottomLeft => new Vector2(0, screenHeight),
            UIAnchor.BottomCenter => new Vector2(screenWidth * 0.5f, screenHeight),
            UIAnchor.BottomRight => new Vector2(screenWidth, screenHeight),
            _ => Vector2.Zero,
        };

        var pivotOffset = new Vector2(Size.X * Pivot.X, Size.Y * Pivot.Y);
        var pos = anchorOffset + Position - pivotOffset;

        if (Parent != null)
            pos += Parent.GetScreenPosition(screenWidth, screenHeight) + new Vector2(Parent.Padding.X, Parent.Padding.Y);

        return pos;
    }

    public bool ContainsPoint(Vector2 point, float screenWidth, float screenHeight)
    {
        var pos = GetScreenPosition(screenWidth, screenHeight);
        return point.X >= pos.X && point.X <= pos.X + Size.X &&
               point.Y >= pos.Y && point.Y <= pos.Y + Size.Y;
    }

    // ─── Virtual Render ───

    public virtual void Render(UIRenderContext ctx)
    {
        if (!Visible || Opacity <= 0) return;

        var pos = GetScreenPosition(ctx.ScreenWidth, ctx.ScreenHeight);
        var effectiveOpacity = Opacity * (Parent?.Opacity ?? 1f);

        // Background
        if (BackgroundColor.W > 0)
        {
            var bg = BackgroundColor;
            bg.W *= effectiveOpacity;
            ctx.DrawRect(pos, Size, bg);
        }

        // Render children
        foreach (var child in Children.OrderBy(c => c.ZOrder))
            child.Render(ctx);
    }
}

// ─────────────────────────────────────────────────
// UI Panel
// ─────────────────────────────────────────────────

public class UIPanel : UIElement
{
    public float BorderRadius { get; set; } = 0f;
    public Vector4 BorderColor { get; set; } = new(0.3f, 0.3f, 0.3f, 1f);
    public float BorderWidth { get; set; } = 0f;

    public UIPanel()
    {
        BackgroundColor = new Vector4(0.1f, 0.1f, 0.12f, 0.9f);
        Size = new Vector2(300, 200);
    }

    public override void Render(UIRenderContext ctx)
    {
        if (!Visible) return;
        var pos = GetScreenPosition(ctx.ScreenWidth, ctx.ScreenHeight);
        var effectiveOpacity = Opacity * (Parent?.Opacity ?? 1f);

        // Border
        if (BorderWidth > 0)
        {
            var bc = BorderColor; bc.W *= effectiveOpacity;
            ctx.DrawRect(pos - new Vector2(BorderWidth), Size + new Vector2(BorderWidth * 2), bc);
        }

        // Background
        var bg = BackgroundColor; bg.W *= effectiveOpacity;
        ctx.DrawRect(pos, Size, bg);

        foreach (var child in Children.OrderBy(c => c.ZOrder))
            child.Render(ctx);
    }
}

// ─────────────────────────────────────────────────
// UI Label
// ─────────────────────────────────────────────────

public class UILabel : UIElement
{
    public string Text { get; set; } = "";
    public float FontSize { get; set; } = 14f;
    public Vector4 TextColor { get; set; } = new(1, 1, 1, 1);
    public TextAlignment Align { get; set; } = TextAlignment.Left;

    public UILabel() { Size = new Vector2(200, 20); }
    public UILabel(string text, float fontSize = 14f)
    {
        Text = text;
        FontSize = fontSize;
        Size = new Vector2(text.Length * fontSize * 0.6f, fontSize + 4);
    }

    public override void Render(UIRenderContext ctx)
    {
        if (!Visible || string.IsNullOrEmpty(Text)) return;
        var pos = GetScreenPosition(ctx.ScreenWidth, ctx.ScreenHeight);
        var tc = TextColor; tc.W *= Opacity * (Parent?.Opacity ?? 1f);
        ctx.DrawText(Text, pos, FontSize, tc, Align);
    }
}

public enum TextAlignment { Left, Center, Right }

// ─────────────────────────────────────────────────
// UI Button
// ─────────────────────────────────────────────────

public class UIButton : UIElement
{
    public string Text { get; set; } = "Button";
    public float FontSize { get; set; } = 14f;
    public Vector4 TextColor { get; set; } = new(1, 1, 1, 1);
    public Vector4 HoverColor { get; set; } = new(0.25f, 0.25f, 0.3f, 1f);
    public Vector4 PressColor { get; set; } = new(0.15f, 0.15f, 0.2f, 1f);
    public Vector4 DisabledColor { get; set; } = new(0.3f, 0.3f, 0.3f, 0.5f);

    public UIButton()
    {
        BackgroundColor = new Vector4(0.2f, 0.2f, 0.25f, 1f);
        Size = new Vector2(120, 36);
    }

    public UIButton(string text, Action<UIElement>? onClick = null) : this()
    {
        Text = text;
        OnClick = onClick;
    }

    public override void Render(UIRenderContext ctx)
    {
        if (!Visible) return;
        var pos = GetScreenPosition(ctx.ScreenWidth, ctx.ScreenHeight);
        var effectiveOpacity = Opacity * (Parent?.Opacity ?? 1f);

        // Pick color based on state
        Vector4 bg;
        if (!IsEnabled) bg = DisabledColor;
        else if (IsPressed) bg = PressColor;
        else if (IsHovered) bg = HoverColor;
        else bg = BackgroundColor;

        bg.W *= effectiveOpacity;
        ctx.DrawRect(pos, Size, bg);

        // Centered text
        var tc = IsEnabled ? TextColor : new Vector4(0.5f, 0.5f, 0.5f, 1f);
        tc.W *= effectiveOpacity;
        var textPos = pos + new Vector2(Size.X * 0.5f, Size.Y * 0.5f - FontSize * 0.5f);
        ctx.DrawText(Text, textPos, FontSize, tc, TextAlignment.Center);
    }
}

// ─────────────────────────────────────────────────
// UI Slider
// ─────────────────────────────────────────────────

public class UISlider : UIElement
{
    public float Value { get; set; } = 0.5f;
    public float MinValue { get; set; } = 0f;
    public float MaxValue { get; set; } = 1f;
    public Vector4 TrackColor { get; set; } = new(0.25f, 0.25f, 0.3f, 1f);
    public Vector4 FillColor { get; set; } = new(0.3f, 0.6f, 1f, 1f);
    public Vector4 HandleColor { get; set; } = new(1, 1, 1, 1f);
    public Action<float>? OnValueChanged { get; set; }

    public UISlider()
    {
        Size = new Vector2(200, 20);
    }

    public float NormalizedValue => (Value - MinValue) / (MaxValue - MinValue);

    public override void Render(UIRenderContext ctx)
    {
        if (!Visible) return;
        var pos = GetScreenPosition(ctx.ScreenWidth, ctx.ScreenHeight);
        var effectiveOpacity = Opacity * (Parent?.Opacity ?? 1f);

        // Track
        var tc = TrackColor; tc.W *= effectiveOpacity;
        ctx.DrawRect(pos + new Vector2(0, Size.Y * 0.3f), new Vector2(Size.X, Size.Y * 0.4f), tc);

        // Fill
        float fillWidth = Size.X * NormalizedValue;
        var fc = FillColor; fc.W *= effectiveOpacity;
        ctx.DrawRect(pos + new Vector2(0, Size.Y * 0.3f), new Vector2(fillWidth, Size.Y * 0.4f), fc);

        // Handle
        float handleX = pos.X + fillWidth - 6;
        var hc = HandleColor; hc.W *= effectiveOpacity;
        ctx.DrawRect(new Vector2(handleX, pos.Y), new Vector2(12, Size.Y), hc);
    }

    public void SetFromMouse(float mouseX, float screenWidth, float screenHeight)
    {
        var pos = GetScreenPosition(screenWidth, screenHeight);
        float t = Math.Clamp((mouseX - pos.X) / Size.X, 0, 1);
        Value = MinValue + t * (MaxValue - MinValue);
        OnValueChanged?.Invoke(Value);
    }
}

// ─────────────────────────────────────────────────
// UI Toggle
// ─────────────────────────────────────────────────

public class UIToggle : UIElement
{
    public bool IsOn { get; set; } = false;
    public string Label { get; set; } = "";
    public Vector4 OnColor { get; set; } = new(0.3f, 0.7f, 0.4f, 1f);
    public Vector4 OffColor { get; set; } = new(0.35f, 0.35f, 0.4f, 1f);
    public Action<bool>? OnToggled { get; set; }

    public UIToggle()
    {
        Size = new Vector2(150, 24);
    }

    public UIToggle(string label, bool initial = false, Action<bool>? onToggled = null) : this()
    {
        Label = label; IsOn = initial; OnToggled = onToggled;
    }

    public void Toggle()
    {
        IsOn = !IsOn;
        OnToggled?.Invoke(IsOn);
    }

    public override void Render(UIRenderContext ctx)
    {
        if (!Visible) return;
        var pos = GetScreenPosition(ctx.ScreenWidth, ctx.ScreenHeight);
        var effectiveOpacity = Opacity * (Parent?.Opacity ?? 1f);

        // Checkbox
        float boxSize = Size.Y - 4;
        var boxColor = IsOn ? OnColor : OffColor;
        boxColor.W *= effectiveOpacity;
        ctx.DrawRect(pos + new Vector2(2, 2), new Vector2(boxSize, boxSize), boxColor);

        // Label
        if (!string.IsNullOrEmpty(Label))
        {
            var tc = new Vector4(1, 1, 1, effectiveOpacity);
            ctx.DrawText(Label, pos + new Vector2(boxSize + 8, 3), 13f, tc, TextAlignment.Left);
        }
    }
}

// ─────────────────────────────────────────────────
// UI Progress Bar
// ─────────────────────────────────────────────────

public class UIProgressBar : UIElement
{
    public float Value { get; set; } = 1f;   // 0-1
    public Vector4 FillColor { get; set; } = new(0.2f, 0.8f, 0.3f, 1f);
    public Vector4 BarBackgroundColor { get; set; } = new(0.15f, 0.15f, 0.2f, 1f);
    public bool ShowText { get; set; } = false;
    public string? LabelText { get; set; }

    public UIProgressBar()
    {
        Size = new Vector2(200, 20);
    }

    /// <summary>Auto-color: green → yellow → red as value decreases.</summary>
    public static Vector4 HealthColor(float normalizedValue)
    {
        if (normalizedValue > 0.6f) return new(0.2f, 0.8f, 0.3f, 1f);       // Green
        if (normalizedValue > 0.3f) return new(0.9f, 0.8f, 0.15f, 1f);      // Yellow
        return new(0.9f, 0.2f, 0.15f, 1f);                                   // Red
    }

    public override void Render(UIRenderContext ctx)
    {
        if (!Visible) return;
        var pos = GetScreenPosition(ctx.ScreenWidth, ctx.ScreenHeight);
        var effectiveOpacity = Opacity * (Parent?.Opacity ?? 1f);

        // Background
        var bg = BarBackgroundColor; bg.W *= effectiveOpacity;
        ctx.DrawRect(pos, Size, bg);

        // Fill
        float fillWidth = Size.X * Math.Clamp(Value, 0, 1);
        var fc = FillColor; fc.W *= effectiveOpacity;
        ctx.DrawRect(pos, new Vector2(fillWidth, Size.Y), fc);

        // Text
        if (ShowText)
        {
            string text = LabelText ?? $"{Value * 100:F0}%";
            var tc = new Vector4(1, 1, 1, effectiveOpacity);
            ctx.DrawText(text, pos + new Vector2(Size.X * 0.5f, 2), 12f, tc, TextAlignment.Center);
        }
    }
}

// ─────────────────────────────────────────────────
// UI Layout Containers
// ─────────────────────────────────────────────────

public class UIRow : UIElement
{
    public float Spacing { get; set; } = 8f;

    public override void Render(UIRenderContext ctx)
    {
        if (!Visible) return;

        // Auto-layout children horizontally
        float xOffset = Padding.X;
        foreach (var child in Children)
        {
            child.Position = new Vector2(xOffset, Padding.Y);
            xOffset += child.Size.X + Spacing;
        }

        base.Render(ctx);
    }
}

public class UIColumn : UIElement
{
    public float Spacing { get; set; } = 4f;

    public override void Render(UIRenderContext ctx)
    {
        if (!Visible) return;

        // Auto-layout children vertically
        float yOffset = Padding.Y;
        foreach (var child in Children)
        {
            child.Position = new Vector2(Padding.X, yOffset);
            yOffset += child.Size.Y + Spacing;
        }

        base.Render(ctx);
    }
}

// ─────────────────────────────────────────────────
// UI Theme
// ─────────────────────────────────────────────────

public class UITheme
{
    public string Name { get; set; } = "dark";

    // Colors
    public Vector4 PanelBackground { get; set; }
    public Vector4 ButtonNormal { get; set; }
    public Vector4 ButtonHover { get; set; }
    public Vector4 ButtonPress { get; set; }
    public Vector4 TextPrimary { get; set; }
    public Vector4 TextSecondary { get; set; }
    public Vector4 Accent { get; set; }
    public Vector4 Border { get; set; }
    public Vector4 HealthHigh { get; set; }
    public Vector4 HealthMid { get; set; }
    public Vector4 HealthLow { get; set; }

    // Sizing
    public float FontSize { get; set; } = 14f;
    public float ButtonHeight { get; set; } = 36f;
    public float Spacing { get; set; } = 8f;
    public float Padding { get; set; } = 12f;

    // ─── Presets ───

    public static UITheme Dark => new()
    {
        Name = "dark",
        PanelBackground = new(0.08f, 0.08f, 0.1f, 0.92f),
        ButtonNormal = new(0.18f, 0.18f, 0.22f, 1f),
        ButtonHover = new(0.25f, 0.25f, 0.3f, 1f),
        ButtonPress = new(0.12f, 0.12f, 0.16f, 1f),
        TextPrimary = new(0.95f, 0.95f, 0.97f, 1f),
        TextSecondary = new(0.6f, 0.6f, 0.65f, 1f),
        Accent = new(0.3f, 0.6f, 1f, 1f),
        Border = new(0.25f, 0.25f, 0.3f, 1f),
        HealthHigh = new(0.2f, 0.8f, 0.3f, 1f),
        HealthMid = new(0.9f, 0.8f, 0.15f, 1f),
        HealthLow = new(0.9f, 0.2f, 0.15f, 1f),
    };

    public static UITheme Military => new()
    {
        Name = "military",
        PanelBackground = new(0.06f, 0.08f, 0.05f, 0.9f),
        ButtonNormal = new(0.15f, 0.18f, 0.12f, 1f),
        ButtonHover = new(0.22f, 0.26f, 0.18f, 1f),
        ButtonPress = new(0.1f, 0.12f, 0.08f, 1f),
        TextPrimary = new(0.85f, 0.9f, 0.75f, 1f),
        TextSecondary = new(0.55f, 0.6f, 0.45f, 1f),
        Accent = new(0.7f, 0.8f, 0.3f, 1f),
        Border = new(0.25f, 0.28f, 0.2f, 1f),
        HealthHigh = new(0.2f, 0.75f, 0.3f, 1f),
        HealthMid = new(0.85f, 0.75f, 0.15f, 1f),
        HealthLow = new(0.85f, 0.2f, 0.15f, 1f),
    };

    public static UITheme Light => new()
    {
        Name = "light",
        PanelBackground = new(0.92f, 0.92f, 0.94f, 0.95f),
        ButtonNormal = new(0.82f, 0.82f, 0.85f, 1f),
        ButtonHover = new(0.75f, 0.75f, 0.8f, 1f),
        ButtonPress = new(0.68f, 0.68f, 0.72f, 1f),
        TextPrimary = new(0.1f, 0.1f, 0.12f, 1f),
        TextSecondary = new(0.4f, 0.4f, 0.45f, 1f),
        Accent = new(0.2f, 0.5f, 0.9f, 1f),
        Border = new(0.7f, 0.7f, 0.75f, 1f),
        HealthHigh = new(0.15f, 0.7f, 0.25f, 1f),
        HealthMid = new(0.85f, 0.7f, 0.1f, 1f),
        HealthLow = new(0.85f, 0.15f, 0.1f, 1f),
    };
}

// ─────────────────────────────────────────────────
// UI Render Context (abstraction over UIRenderer)
// ─────────────────────────────────────────────────

public class UIRenderContext
{
    public float ScreenWidth { get; set; }
    public float ScreenHeight { get; set; }

    // Render callbacks — wired to UIRenderer
    public Action<Vector2, Vector2, Vector4>? DrawRectFn { get; set; }
    public Action<string, Vector2, float, Vector4, TextAlignment>? DrawTextFn { get; set; }

    public void DrawRect(Vector2 pos, Vector2 size, Vector4 color)
    {
        DrawRectFn?.Invoke(pos, size, color);
    }

    public void DrawText(string text, Vector2 pos, float fontSize, Vector4 color, TextAlignment align = TextAlignment.Left)
    {
        DrawTextFn?.Invoke(text, pos, fontSize, color, align);
    }
}

// ─────────────────────────────────────────────────
// UI Manager — Root of UI tree
// ─────────────────────────────────────────────────

public class UIManager
{
    private readonly List<UIElement> _roots = new();
    private readonly UIRenderContext _ctx = new();
    private UITheme _theme = UITheme.Dark;
    private UIElement? _focusedElement;
    private UIElement? _hoveredElement;

    public UITheme Theme
    {
        get => _theme;
        set => _theme = value;
    }

    public static UIManager Instance { get; } = new();

    // ─── Element Management ───

    public T AddRoot<T>(T element) where T : UIElement
    {
        _roots.Add(element);
        return element;
    }

    public void RemoveRoot(UIElement element)
    {
        _roots.Remove(element);
    }

    public UIElement? FindById(string id)
    {
        foreach (var root in _roots)
        {
            var found = root.FindById(id);
            if (found != null) return found;
        }
        return null;
    }

    // ─── Input Handling ───

    public void HandleMouseMove(float x, float y, float screenWidth, float screenHeight)
    {
        var point = new Vector2(x, y);
        UIElement? newHovered = null;

        foreach (var root in _roots)
            FindHovered(root, point, screenWidth, screenHeight, ref newHovered);

        if (newHovered != _hoveredElement)
        {
            if (_hoveredElement != null)
            {
                _hoveredElement.IsHovered = false;
                _hoveredElement.OnHoverExit?.Invoke(_hoveredElement);
            }
            if (newHovered != null)
            {
                newHovered.IsHovered = true;
                newHovered.OnHoverEnter?.Invoke(newHovered);
            }
            _hoveredElement = newHovered;
        }
    }

    public void HandleMouseDown(float x, float y, float screenWidth, float screenHeight)
    {
        var point = new Vector2(x, y);
        foreach (var root in _roots)
        {
            var hit = FindHit(root, point, screenWidth, screenHeight);
            if (hit != null && hit.IsEnabled)
            {
                hit.IsPressed = true;
                _focusedElement = hit;

                // Special handling for toggles
                if (hit is UIToggle toggle)
                    toggle.Toggle();

                // Special handling for sliders
                if (hit is UISlider slider)
                    slider.SetFromMouse(x, screenWidth, screenHeight);

                return;
            }
        }
    }

    public void HandleMouseUp(float x, float y, float screenWidth, float screenHeight)
    {
        if (_focusedElement != null)
        {
            if (_focusedElement.IsPressed && _focusedElement.ContainsPoint(new Vector2(x, y), screenWidth, screenHeight))
            {
                _focusedElement.OnClick?.Invoke(_focusedElement);
            }
            _focusedElement.IsPressed = false;
            _focusedElement = null;
        }
    }

    private void FindHovered(UIElement element, Vector2 point, float sw, float sh, ref UIElement? result)
    {
        if (!element.Visible) return;
        if (element.ContainsPoint(point, sw, sh))
            result = element;
        foreach (var child in element.Children)
            FindHovered(child, point, sw, sh, ref result);
    }

    private UIElement? FindHit(UIElement element, Vector2 point, float sw, float sh)
    {
        if (!element.Visible) return null;
        // Check children first (they're on top)
        for (int i = element.Children.Count - 1; i >= 0; i--)
        {
            var hit = FindHit(element.Children[i], point, sw, sh);
            if (hit != null) return hit;
        }
        if (element.ContainsPoint(point, sw, sh) && element.OnClick != null)
            return element;
        return null;
    }

    // ─── Rendering ───

    public void Render(float screenWidth, float screenHeight)
    {
        _ctx.ScreenWidth = screenWidth;
        _ctx.ScreenHeight = screenHeight;

        foreach (var root in _roots.OrderBy(r => r.ZOrder))
        {
            if (root.Visible)
                root.Render(_ctx);
        }
    }

    public void SetRenderCallbacks(
        Action<Vector2, Vector2, Vector4> drawRect,
        Action<string, Vector2, float, Vector4, TextAlignment> drawText)
    {
        _ctx.DrawRectFn = drawRect;
        _ctx.DrawTextFn = drawText;
    }

    // ─── HUD Convenience Builders ───

    /// <summary>Create a standard game HUD with health bar, ammo, and minimap frame.</summary>
    public UIElement CreateGameHUD(string hudId = "game_hud")
    {
        var hud = AddRoot(new UIElement { Id = hudId, Visible = true });

        // Health bar — bottom left
        var healthBar = hud.AddChild(new UIProgressBar
        {
            Id = "health_bar",
            Anchor = UIAnchor.BottomLeft,
            Position = new Vector2(20, -60),
            Size = new Vector2(250, 22),
            FillColor = _theme.HealthHigh,
            Value = 1f,
            ShowText = true,
            LabelText = "HP: 100",
        });

        // Ammo counter — bottom right
        var ammoLabel = hud.AddChild(new UILabel
        {
            Id = "ammo_label",
            Anchor = UIAnchor.BottomRight,
            Position = new Vector2(-180, -60),
            Text = "AMMO: 30 / 120",
            FontSize = 16f,
            TextColor = _theme.TextPrimary,
        });

        // Score — top center
        var scoreLabel = hud.AddChild(new UILabel
        {
            Id = "score_label",
            Anchor = UIAnchor.TopCenter,
            Position = new Vector2(-60, 15),
            Text = "SCORE: 0",
            FontSize = 18f,
            TextColor = _theme.Accent,
        });

        // Minimap background — top right
        var minimap = hud.AddChild(new UIPanel
        {
            Id = "minimap_frame",
            Anchor = UIAnchor.TopRight,
            Position = new Vector2(-170, 10),
            Size = new Vector2(160, 160),
            BackgroundColor = new Vector4(0, 0, 0, 0.6f),
            BorderColor = _theme.Border,
            BorderWidth = 2,
        });

        return hud;
    }

    /// <summary>Create a pause menu overlay.</summary>
    public UIPanel CreatePauseMenu(
        Action? onResume = null,
        Action? onSave = null,
        Action? onLoad = null,
        Action? onQuit = null)
    {
        var panel = AddRoot(new UIPanel
        {
            Id = "pause_menu",
            Anchor = UIAnchor.Center,
            Pivot = new Vector2(0.5f, 0.5f),
            Size = new Vector2(300, 350),
            BackgroundColor = _theme.PanelBackground,
            BorderColor = _theme.Border,
            BorderWidth = 2,
            Visible = false,
        });

        var column = panel.AddChild(new UIColumn
        {
            Position = new Vector2(40, 30),
            Spacing = 12,
        });

        column.AddChild(new UILabel("PAUSED", 24f) { TextColor = _theme.Accent });
        column.AddChild(new UIButton("Resume", _ => { panel.Visible = false; onResume?.Invoke(); })
        {
            Size = new Vector2(220, 40), BackgroundColor = _theme.ButtonNormal,
            HoverColor = _theme.ButtonHover, PressColor = _theme.ButtonPress,
        });
        column.AddChild(new UIButton("Save Game", _ => onSave?.Invoke())
        {
            Size = new Vector2(220, 40), BackgroundColor = _theme.ButtonNormal,
            HoverColor = _theme.ButtonHover, PressColor = _theme.ButtonPress,
        });
        column.AddChild(new UIButton("Load Game", _ => onLoad?.Invoke())
        {
            Size = new Vector2(220, 40), BackgroundColor = _theme.ButtonNormal,
            HoverColor = _theme.ButtonHover, PressColor = _theme.ButtonPress,
        });
        column.AddChild(new UIButton("Quit", _ => onQuit?.Invoke())
        {
            Size = new Vector2(220, 40),
            BackgroundColor = new Vector4(0.6f, 0.15f, 0.15f, 1f),
            HoverColor = new Vector4(0.7f, 0.2f, 0.2f, 1f),
        });

        return panel;
    }
}
