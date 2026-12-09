using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using MxU.Slides.Core.Scene;

namespace MxU.Slides.Windows.Rendering;

/// <summary>
/// Draws an item with a blend mode (<see cref="SceneBlendMode"/>): Screen and Add let a light
/// leak or a flare filmed on black add its light to what's under it, Multiply lets a paper
/// texture filmed on white darken it. The Mac draws these with Metal blend states. WPF has no
/// blend modes, but it does mix every picture onto what's under it the same way ("source over",
/// with colours already multiplied by their see-through amount):
/// <c>result = item colour + under × (1 − item alpha)</c>. So the shader only has to choose what
/// alpha to hand on:
/// <list type="bullet">
/// <item><b>Add</b>: the colour with alpha 0. The result is item + under, exactly.</item>
/// <item><b>Screen</b>: the colour with alpha = its darkest channel. True Screen is
/// item + under × (1 − item) per colour channel. One alpha can't do that for every colour, so
/// this is exact for white and grey light and for pure colours, and a little brighter than the
/// Mac (between Screen and Add) for mixed colours like orange. It never darkens what's under it.</item>
/// <item><b>Multiply</b>: no colour, and alpha = alpha − brightness. The result is
/// under × brightness where the item is solid, and the under untouched where the item is clear.
/// It darkens but does not tint: exact for black, white and grey (paper, grain), while a coloured
/// item darkens by its brightness only. So Multiply on a Mac slide's own objects is still drawn
/// Normal (SlideSceneBuilder), and this is used for media looks.</item>
/// </list>
/// A ps_2_0 shader, so it is also drawn in software (thumbnails, recordings, the self-test's pictures).
/// </summary>
public sealed class BlendEffect : ShaderEffect
{
    // c0.x: 0 normal (drawn as it is), 1 screen, 2 add, 3 multiply.
    private const string Hlsl = """
        sampler2D input : register(s0);
        float4 mode : register(c0);

        float4 main(float2 uv : TEXCOORD) : COLOR
        {
            float4 c = tex2D(input, uv);
            if (mode.x < 0.5) return c;
            if (mode.x > 2.5)
            {
                float light = dot(c.rgb, float3(0.2126, 0.7152, 0.0722));
                return float4(0, 0, 0, saturate(c.a - light));
            }
            if (mode.x > 1.5) return float4(c.rgb, 0);
            return float4(c.rgb, min(min(c.r, c.g), c.b));
        }
        """;

    public static readonly DependencyProperty InputProperty = RegisterPixelShaderSamplerProperty("Input", typeof(BlendEffect), 0, SamplingMode.Bilinear);

    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(nameof(Mode), typeof(Point4D), typeof(BlendEffect),
        new UIPropertyMetadata(new Point4D(0, 0, 0, 0), PixelShaderConstantCallback(0)));

    private static PixelShader? Shader =>
        RenderCapability.IsPixelShaderVersionSupported(2, 0) || RenderCapability.IsPixelShaderVersionSupportedInSoftware(2, 0)
            ? ShaderCompiler.Compile("Blend", Hlsl, target: "ps_2_0")
            : null;

    /// <summary>Compiles the shader ahead of time on any thread (TransitionShaders.WarmUp).</summary>
    internal static void Precompile() => ShaderCompiler.Compile("Blend", Hlsl, target: "ps_2_0");

    /// <summary>True when this PC can draw blend modes; otherwise items are drawn as they are.</summary>
    public static bool IsSupported => Shader is not null;

    public BlendEffect(SceneBlendMode blend)
    {
        PixelShader = Shader;
        UpdateShaderValue(InputProperty);
        Blend = blend;
        // WPF sends a constant to the shader only when the property changes. Send it once now, or a
        // value that happens to equal the default would never arrive and the shader would read 0.
        UpdateShaderValue(ModeProperty);
    }

    public Brush Input
    {
        get => (Brush)GetValue(InputProperty);
        set => SetValue(InputProperty, value);
    }

    private Point4D Mode
    {
        get => (Point4D)GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    /// <summary>The blend drawn (Normal draws the item as it is, as if there were no effect).</summary>
    public SceneBlendMode Blend
    {
        get => Mode.X switch { 2 => SceneBlendMode.Add, 3 => SceneBlendMode.Multiply, 1 => SceneBlendMode.Screen, _ => SceneBlendMode.Normal };
        set => Mode = new Point4D(value switch { SceneBlendMode.Screen => 1, SceneBlendMode.Add => 2, SceneBlendMode.Multiply => 3, _ => 0 }, 0, 0, 0);
    }
}
