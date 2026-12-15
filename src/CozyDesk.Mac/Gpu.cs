using System.Numerics;
using System.Runtime.InteropServices;
using static CozyDesk.Mac.Mac;

namespace CozyDesk.Mac;

/// <summary>One picture to draw: a box in its own space, placed by a transform, cut from a texture and tinted.</summary>
[StructLayout(LayoutKind.Sequential)]
struct Quad
{
    public Matrix3x2 Transform;
    public Vector4 Box;     // left, top, right, bottom
    public Vector4 Source;  // in 0..1 of the texture
    public Vector4 Colour;  // straight alpha: the shader premultiplies it
}

/// <summary>A picture on the GPU, with its size in pixels.</summary>
sealed class Texture(nint handle, int width, int height) : IDisposable
{
    public nint Handle { get; private set; } = handle;
    public int Width { get; } = width;
    public int Height { get; } = height;

    /// <summary>Replaces every pixel, given as premultiplied ARGB with the top row first.</summary>
    public unsafe void Update(ReadOnlySpan<uint> pixels)
    {
        fixed (uint* p = pixels)
            Send(Handle, Mac.Sel("replaceRegion:mipmapLevel:withBytes:bytesPerRow:"), new Region(0, 0, 0, (nuint)Width, (nuint)Height, 1), 0, p, Width * 4);
    }

    public void Dispose()
    {
        Drop(Handle);
        Handle = 0;
    }
}

/// <summary>
/// The GPU objects every screen shares: one shader that draws a batch of pictures in a single call, as Direct2D's
/// sprite batch does on Windows. Each screen fills a list of <see cref="Quad"/>s and hands it over once a frame.
/// </summary>
sealed unsafe class Gpu : IDisposable
{
    const string Shader = """
        #include <metal_stdlib>
        using namespace metal;
        struct Quad { packed_float2 m0; packed_float2 m1; packed_float2 t; packed_float4 box; packed_float4 src; packed_float4 colour; };
        struct Out { float4 position [[position]]; float2 uv; float4 colour; };
        vertex Out quad_vertex(uint v [[vertex_id]], uint i [[instance_id]], const device Quad* quads [[buffer(0)]], constant float2& size [[buffer(1)]])
        {
            Quad q = quads[i];
            float2 k = float2(v & 1, v >> 1);
            float4 box = float4(q.box), src = float4(q.src), c = float4(q.colour);
            float2 local = mix(box.xy, box.zw, k);
            float2 at = float2(q.m0) * local.x + float2(q.m1) * local.y + float2(q.t);
            Out o;
            o.position = float4(at.x / size.x * 2 - 1, 1 - at.y / size.y * 2, 0, 1);
            o.uv = mix(src.xy, src.zw, k);
            o.colour = float4(c.rgb * c.a, c.a);
            return o;
        }
        fragment float4 quad_fragment(Out in [[stage_in]], texture2d<float> picture [[texture(0)]], sampler s [[sampler(0)]])
        {
            return picture.sample(s, in.uv) * in.colour;
        }
        """;

    public nint Device { get; }
    public nint Queue { get; }
    public string Name { get; }
    readonly nint _pipeline, _smooth, _sharp;

    Gpu(nint device)
    {
        Device = device;
        Name = Read(Send(device, Sel("name")));
        Queue = Send(device, Sel("newCommandQueue"));
        nint error = 0;
        nint library = Send(device, Sel("newLibraryWithSource:options:error:"), Text(Shader), 0, (nint)(&error));
        if (library == 0) throw new InvalidOperationException("The shader did not compile: " + Read(Send(error, Sel("localizedDescription"))));
        nint describe = New("MTLRenderPipelineDescriptor");
        Send(describe, Sel("setVertexFunction:"), Send(library, Sel("newFunctionWithName:"), Text("quad_vertex")));
        Send(describe, Sel("setFragmentFunction:"), Send(library, Sel("newFunctionWithName:"), Text("quad_fragment")));
        nint colour = Send(Send(describe, Sel("colorAttachments")), Sel("objectAtIndexedSubscript:"), 0);
        Send(colour, Sel("setPixelFormat:"), 80); // BGRA8Unorm
        Send(colour, Sel("setBlendingEnabled:"), 1);
        // Premultiplied: what is underneath shows through by however transparent the picture is.
        Send(colour, Sel("setSourceRGBBlendFactor:"), 1);
        Send(colour, Sel("setSourceAlphaBlendFactor:"), 1);
        Send(colour, Sel("setDestinationRGBBlendFactor:"), 5);
        Send(colour, Sel("setDestinationAlphaBlendFactor:"), 5);
        _pipeline = Send(device, Sel("newRenderPipelineStateWithDescriptor:error:"), describe, (nint)(&error));
        Drop(describe);
        Drop(library);
        if (_pipeline == 0) throw new InvalidOperationException("No pipeline: " + Read(Send(error, Sel("localizedDescription"))));
        _smooth = Sampler(1);
        _sharp = Sampler(0);
    }

    /// <summary>The Mac's GPU, or null if it has none that Metal can use.</summary>
    public static Gpu? Open()
    {
        nint device = MTLCreateSystemDefaultDevice();
        return device == 0 ? null : new Gpu(device);
    }

    nint Sampler(int filter)
    {
        nint describe = New("MTLSamplerDescriptor");
        Send(describe, Sel("setMinFilter:"), filter);
        Send(describe, Sel("setMagFilter:"), filter);
        Send(describe, Sel("setSAddressMode:"), 0); // clamp to edge
        Send(describe, Sel("setTAddressMode:"), 0);
        nint sampler = Send(Device, Sel("newSamplerStateWithDescriptor:"), describe);
        Drop(describe);
        return sampler;
    }

    public Texture NewTexture(ReadOnlySpan<uint> pixels, int width, int height)
    {
        nint describe = Send(Class("MTLTextureDescriptor"), Sel("texture2DDescriptorWithPixelFormat:width:height:mipmapped:"), 80, width, height, 0);
        Send(describe, Sel("setUsage:"), 1); // read by shaders
        var texture = new Texture(Send(Device, Sel("newTextureWithDescriptor:"), describe), width, height);
        if (!pixels.IsEmpty) texture.Update(pixels);
        return texture;
    }

    /// <summary>Hands one frame to the GPU. Each run draws some of the quads from one texture.
    /// Returns the work sent, kept, so the caller can wait for it before writing to the buffer again.</summary>
    public nint Draw(nint layer, nint buffer, ReadOnlySpan<(Texture Texture, bool Sharp, int First, int Count)> runs, float width, float height)
    {
        nint drawable = Send(layer, Sel("nextDrawable"));
        if (drawable == 0) return 0;
        nint pass = Send(Class("MTLRenderPassDescriptor"), Sel("renderPassDescriptor"));
        nint target = Send(Send(pass, Sel("colorAttachments")), Sel("objectAtIndexedSubscript:"), 0);
        Send(target, Sel("setTexture:"), Send(drawable, Sel("texture")));
        Send(target, Sel("setLoadAction:"), 2); // clear
        Send(target, Sel("setStoreAction:"), 1);
        Send(target, Sel("setClearColor:"), new Colour(0, 0, 0, 0));
        nint commands = Send(Queue, Sel("commandBuffer"));
        nint encoder = Send(commands, Sel("renderCommandEncoderWithDescriptor:"), pass);
        Send(encoder, Sel("setRenderPipelineState:"), _pipeline);
        Send(encoder, Sel("setVertexBuffer:offset:atIndex:"), buffer, 0, 0);
        var size = new Vector2(width, height);
        Send(encoder, Sel("setVertexBytes:length:atIndex:"), &size, sizeof(Vector2), 1);
        foreach (var (texture, sharp, first, count) in runs)
        {
            if (count == 0) continue;
            Send(encoder, Sel("setFragmentTexture:atIndex:"), texture.Handle, 0);
            Send(encoder, Sel("setFragmentSamplerState:atIndex:"), sharp ? _sharp : _smooth, 0);
            Send(encoder, Sel("drawPrimitives:vertexStart:vertexCount:instanceCount:baseInstance:"), 4 /* triangle strip */, 0, 4, count, first);
        }
        Send(encoder, Sel("endEncoding"));
        Send(commands, Sel("presentDrawable:"), drawable);
        Send(commands, Sel("commit"));
        return Keep(commands);
    }

    /// <summary>Waits for work sent earlier, if the GPU is still on it, and lets it go.</summary>
    public static void Finish(ref nint commands)
    {
        if (commands == 0) return;
        if (Send(commands, Sel("status")) < 4 /* completed */) Send(commands, Sel("waitUntilCompleted"));
        Drop(commands);
        commands = 0;
    }

    public nint NewBuffer(int bytes) => Send(Device, Sel("newBufferWithLength:options:"), bytes, 0);

    public void Dispose()
    {
        Drop(_pipeline);
        Drop(_smooth);
        Drop(_sharp);
        Drop(Queue);
        Drop(Device);
    }
}
