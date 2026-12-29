using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Arcadia.Core;
using Arcadia.Core.Models;
using Arcadia.UI.Controls;
using SharpDX;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.D3DCompiler;
using SharpDX.DXGI;
using Buffer = SharpDX.Direct3D11.Buffer;
using Device = SharpDX.Direct3D11.Device;

namespace Arcadia.UI.Rendering;

/// <summary>Draws a bounded, animated set of the selected game's neighboring artwork on a D3D11 swap chain.</summary>
public sealed class WheelRenderer : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Vertex
    {
        public Vector2 Position;
        public Vector2 TextureCoordinate;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DrawConstants
    {
        public Vector4 CenterAndScale;
        public Vector4 TintAndOpacity;
    }

    private const int VisibleRadius = 5;
    private readonly Device _device;
    private readonly TextureCache _textures;
    private Buffer? _vertices;
    private Buffer? _constants;
    private VertexShader? _vertexShader;
    private PixelShader? _pixelShader;
    private InputLayout? _inputLayout;
    private SamplerState? _sampler;
    private BlendState? _blendState;
    private bool _disposed;
    private double _targetIndex;
    private double _animatedIndex;
    private bool _hasTarget;

    public WheelMode Mode { get; set; } = WheelMode.Vertical;
    public double AnimationSpeed { get; set; } = 1.0;
    public Arcadia.Core.WheelRenderer.LayoutOptions LayoutOptions { get; set; } = new();
    public int TargetIndex { get; private set; }

    public WheelRenderer(Device device, TextureCache textures)
    {
        _device = device;
        _textures = textures;
        InitializeResources();
    }

    public void SetGames(IReadOnlyList<Game> games, int selectedIndex, bool resetAnimation = false)
    {
        TargetIndex = games.Count == 0 ? 0 : Math.Clamp(selectedIndex, 0, games.Count - 1);
        if (!_hasTarget || resetAnimation)
        {
            _targetIndex = _animatedIndex = TargetIndex;
            _hasTarget = true;
            return;
        }

        int count = games.Count;
        if (count == 0) return;
        var delta = TargetIndex - _targetIndex;
        if (delta > count / 2.0) delta -= count;
        else if (delta < -count / 2.0) delta += count;
        _targetIndex += delta;
    }

    public void Render(DeviceContext context, RenderFrameInfo frame, IReadOnlyList<Game> games)
    {
        if (_disposed || _vertices == null || _constants == null || _inputLayout == null ||
            _vertexShader == null || _pixelShader == null || _sampler == null || games.Count == 0 || frame.Width <= 0 || frame.Height <= 0)
            return;

        if (!_hasTarget) SetGames(games, 0);
        double difference = _targetIndex - _animatedIndex;
        double animationSpeed = double.IsFinite(AnimationSpeed) ? Math.Clamp(AnimationSpeed, 0.1, 3.0) : 1.0;
        _animatedIndex += difference * (1.0 - Math.Exp(-14.0 * animationSpeed * Math.Clamp(frame.DeltaSeconds, 0, 0.1)));
        _textures.DrainCompletedDecodes();

        context.InputAssembler.InputLayout = _inputLayout;
        context.InputAssembler.PrimitiveTopology = PrimitiveTopology.TriangleStrip;
        context.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(_vertices, Marshal.SizeOf<Vertex>(), 0));
        context.VertexShader.Set(_vertexShader);
        context.VertexShader.SetConstantBuffer(0, _constants);
        context.PixelShader.Set(_pixelShader);
        context.PixelShader.SetConstantBuffer(0, _constants);
        context.PixelShader.SetSampler(0, _sampler);
        context.OutputMerger.BlendState = _blendState;

        for (int offset = -VisibleRadius; offset <= VisibleRadius; offset++)
        {
            int gameIndex = Mod((int)Math.Round(_animatedIndex) + offset, games.Count);
            double relative = offset - (_animatedIndex - Math.Floor(_animatedIndex));
            if (_animatedIndex < 0) relative = offset - (_animatedIndex - Math.Ceiling(_animatedIndex));

            var layout = Arcadia.Core.WheelRenderer.CalculateItemLayout(
                gameIndex, _animatedIndex, games.Count, Mode, frame.Width, frame.Height, LayoutOptions);
            if (layout.Opacity <= 0) continue;

            var game = games[gameIndex];
            string artwork = !string.IsNullOrWhiteSpace(game.LogoPath) ? game.LogoPath : game.BoxArtPath;
            var texture = _textures.GetTexture(artwork);
            float width = Math.Min(420f, frame.Width * 0.52f);
            float height = Math.Min(190f, frame.Height * 0.22f);
            if (_textures.TryGetDimensions(artwork, out int imageWidth, out int imageHeight) && imageHeight > 0)
            {
                float imageAspect = (float)imageWidth / imageHeight;
                float boxAspect = width / Math.Max(1, height);
                if (imageAspect > boxAspect) height = width / imageAspect;
                else width = height * imageAspect;
            }
            float scale = (float)layout.Scale;
            float centerX = (float)(layout.X * 2.0 / frame.Width);
            float centerY = (float)(-layout.Y * 2.0 / frame.Height);
            bool selected = Math.Abs(relative) < 0.45;
            var draw = new DrawConstants
            {
                CenterAndScale = new Vector4(centerX, centerY, width * scale / frame.Width, height * scale / frame.Height),
                TintAndOpacity = selected ? new Vector4(1.0f, 1.0f, 1.0f, (float)layout.Opacity) : new Vector4(0.63f, 0.75f, 0.9f, (float)layout.Opacity * 0.78f)
            };

            DataStream mapped;
            context.MapSubresource(_constants, MapMode.WriteDiscard, SharpDX.Direct3D11.MapFlags.None, out mapped);
            try { mapped.Write(draw); }
            finally { context.UnmapSubresource(_constants, 0); mapped.Dispose(); }

            context.PixelShader.SetShaderResource(0, texture);
            context.Draw(4, 0);
        }
        context.PixelShader.SetShaderResource(0, null);
    }

    private void InitializeResources()
    {
        const string shaderSource = @"
cbuffer DrawConstants : register(b0) { float4 centerAndScale; float4 tintAndOpacity; }
Texture2D artwork : register(t0);
SamplerState artworkSampler : register(s0);
struct VertexInput { float2 position : POSITION; float2 uv : TEXCOORD0; };
struct PixelInput { float4 position : SV_POSITION; float2 uv : TEXCOORD0; };
PixelInput VSMain(VertexInput input) {
    PixelInput output;
    output.position = float4(input.position * centerAndScale.zw + centerAndScale.xy, 0.0, 1.0);
    output.uv = input.uv;
    return output;
}
float4 PSMain(PixelInput input) : SV_TARGET {
    float4 sampleColor = artwork.Sample(artworkSampler, input.uv);
    return float4(sampleColor.rgb * tintAndOpacity.rgb, sampleColor.a * tintAndOpacity.a);
}";

        using var vertexBytecode = ShaderBytecode.Compile(shaderSource, "VSMain", "vs_4_0");
        using var pixelBytecode = ShaderBytecode.Compile(shaderSource, "PSMain", "ps_4_0");
        _vertexShader = new VertexShader(_device, vertexBytecode);
        _pixelShader = new PixelShader(_device, pixelBytecode);
        using var signature = ShaderSignature.GetInputSignature(vertexBytecode);
        _inputLayout = new InputLayout(_device, signature, new[]
        {
            new InputElement("POSITION", 0, Format.R32G32_Float, 0, 0),
            new InputElement("TEXCOORD", 0, Format.R32G32_Float, 8, 0)
        });

        var quad = new[]
        {
            new Vertex { Position = new Vector2(-1, -1), TextureCoordinate = new Vector2(0, 1) },
            new Vertex { Position = new Vector2(-1,  1), TextureCoordinate = new Vector2(0, 0) },
            new Vertex { Position = new Vector2( 1, -1), TextureCoordinate = new Vector2(1, 1) },
            new Vertex { Position = new Vector2( 1,  1), TextureCoordinate = new Vector2(1, 0) }
        };
        _vertices = Buffer.Create(_device, BindFlags.VertexBuffer, quad);
        _constants = new Buffer(_device, new BufferDescription
        {
            SizeInBytes = Marshal.SizeOf<DrawConstants>(),
            Usage = ResourceUsage.Dynamic,
            BindFlags = BindFlags.ConstantBuffer,
            CpuAccessFlags = CpuAccessFlags.Write,
            OptionFlags = ResourceOptionFlags.None,
            StructureByteStride = 0
        });
        var samplerDescription = SamplerStateDescription.Default();
        samplerDescription.Filter = Filter.MinMagMipLinear;
        samplerDescription.AddressU = TextureAddressMode.Clamp;
        samplerDescription.AddressV = TextureAddressMode.Clamp;
        samplerDescription.AddressW = TextureAddressMode.Clamp;
        samplerDescription.MaximumLod = float.MaxValue;
        _sampler = new SamplerState(_device, samplerDescription);

        var blendDescription = BlendStateDescription.Default();
        var targetBlend = blendDescription.RenderTarget[0];
        targetBlend.IsBlendEnabled = true;
        targetBlend.SourceBlend = BlendOption.SourceAlpha;
        targetBlend.DestinationBlend = BlendOption.InverseSourceAlpha;
        targetBlend.BlendOperation = BlendOperation.Add;
        targetBlend.SourceAlphaBlend = BlendOption.One;
        targetBlend.DestinationAlphaBlend = BlendOption.InverseSourceAlpha;
        targetBlend.AlphaBlendOperation = BlendOperation.Add;
        blendDescription.RenderTarget[0] = targetBlend;
        _blendState = new BlendState(_device, blendDescription);
    }

    private static int Mod(int value, int count) => ((value % count) + count) % count;

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _sampler?.Dispose();
        _blendState?.Dispose();
        _inputLayout?.Dispose();
        _constants?.Dispose();
        _vertices?.Dispose();
        _pixelShader?.Dispose();
        _vertexShader?.Dispose();
        _sampler = null;
        _blendState = null;
        _inputLayout = null;
        _constants = null;
        _vertices = null;
        _pixelShader = null;
        _vertexShader = null;
    }
}
