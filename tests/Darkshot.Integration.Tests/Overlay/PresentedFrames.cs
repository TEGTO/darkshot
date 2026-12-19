using System.Runtime.InteropServices;

namespace Darkshot.Integration.Tests.Overlay;

// Every frame the compositor presents on the primary monitor (Desktop Duplication): what the user actually sees,
// unlike a screen BitBlt, which waits for the compositor and so never catches a frame missing part of an update.
internal sealed partial class PresentedFrames : IDisposable
{
    private const int WaitTimeout = unchecked((int)0x887A0027); // DXGI_ERROR_WAIT_TIMEOUT
    private static readonly Guid IidDxgiDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    private static readonly Guid IidOutput1 = new("00cddea8-939b-4b83-a340-a685226666cc");
    private static readonly Guid IidTexture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    private readonly nint _device;
    private readonly nint _context;
    private readonly nint _duplication;
    private readonly nint _staging;
    private readonly int _height;

    private PresentedFrames(int width, int height)
    {
        _height = height;
        Check(D3D11CreateDevice(0, 1, 0, 0, 0, 0, 7, out _device, out _, out _context), "D3D11CreateDevice");
        var dxgiDevice = Query(_device, IidDxgiDevice);
        Check(Fn<GetAdapterFn>(dxgiDevice, 7)(dxgiDevice, out var adapter), "GetAdapter");
        Check(Fn<EnumOutputsFn>(adapter, 7)(adapter, 0, out var output), "EnumOutputs");
        var output1 = Query(output, IidOutput1);
        try
        {
            Check(Fn<DuplicateOutputFn>(output1, 22)(output1, _device, out _duplication), "DuplicateOutput");
        }
        finally
        {
            Release(output1);
            Release(output);
            Release(adapter);
            Release(dxgiDevice);
        }

        // B8G8R8A8, CPU-readable staging copy of each frame.
        var desc = new TextureDesc { Width = (uint)width, Height = (uint)height, MipLevels = 1, ArraySize = 1, Format = 87, SampleCount = 1, Usage = 3, CpuAccess = 0x20000 };
        Check(Fn<CreateTexture2DFn>(_device, 5)(_device, ref desc, 0, out _staging), "CreateTexture2D");
    }

    // Null where duplication is unavailable (no GPU output, a remote session, a secure desktop).
    public static PresentedFrames? TryOpen(int width, int height)
    {
        try
        {
            return new PresentedFrames(width, height);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    // The next presented frame (BGRA rows, Pitch pixels apart), or null if only the pointer moved or none came in time.
    public (uint[] Pixels, int Pitch)? Next(uint timeoutMs)
    {
        var hr = Fn<AcquireFn>(_duplication, 8)(_duplication, timeoutMs, out var info, out var resource);
        if (hr == WaitTimeout)
        {
            return null;
        }

        Check(hr, "AcquireNextFrame");
        try
        {
            if (info.LastPresentTime == 0)
            {
                return null;
            }

            var texture = Query(resource, IidTexture2D);
            Fn<CopyResourceFn>(_context, 47)(_context, _staging, texture);
            Release(texture);
            Check(Fn<MapFn>(_context, 14)(_context, _staging, 0, 1, 0, out var mapped), "Map");
            var pitch = (int)mapped.RowPitch / 4;
            var raw = new int[pitch * _height];
            Marshal.Copy(mapped.Data, raw, 0, raw.Length);
            Fn<UnmapFn>(_context, 15)(_context, _staging, 0);
            var pixels = new uint[raw.Length];
            Buffer.BlockCopy(raw, 0, pixels, 0, raw.Length * 4);
            return (pixels, pitch);
        }
        finally
        {
            Release(resource);
            Fn<ReleaseFrameFn>(_duplication, 14)(_duplication);
        }
    }

    public void Dispose()
    {
        Release(_staging);
        Release(_duplication);
        Release(_context);
        Release(_device);
    }

    // COM calls through the vtable; slots are from the Windows SDK headers.
    private static T Fn<T>(nint obj, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * nint.Size));

    private static nint Query(nint obj, Guid iid)
    {
        Check(Fn<QueryFn>(obj, 0)(obj, ref iid, out var result), "QueryInterface");
        return result;
    }

    private static void Release(nint obj)
    {
        if (obj != 0)
        {
            Fn<ReleaseFn>(obj, 2)(obj);
        }
    }

    private static void Check(int hr, string what)
    {
        if (hr < 0)
        {
            throw new InvalidOperationException($"{what} failed: 0x{hr:X8}");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TextureDesc
    {
        public uint Width;
        public uint Height;
        public uint MipLevels;
        public uint ArraySize;
        public uint Format;
        public uint SampleCount;
        public uint SampleQuality;
        public uint Usage;
        public uint Bind;
        public uint CpuAccess;
        public uint Misc;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FrameInfo
    {
        public long LastPresentTime;
        public long LastMouseUpdateTime;
        public uint AccumulatedFrames;
        public int RectsCoalesced;
        public int ProtectedContentMaskedOut;
        public int PointerX;
        public int PointerY;
        public int PointerVisible;
        public uint TotalMetadataBufferSize;
        public uint PointerShapeBufferSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Mapped
    {
        public nint Data;
        public uint RowPitch;
        public uint DepthPitch;
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int QueryFn(nint self, ref Guid iid, out nint result);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ReleaseFn(nint self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetAdapterFn(nint self, out nint adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumOutputsFn(nint self, uint index, out nint output);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DuplicateOutputFn(nint self, nint device, out nint duplication);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CreateTexture2DFn(nint self, ref TextureDesc desc, nint initial, out nint texture);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int AcquireFn(nint self, uint timeout, out FrameInfo info, out nint resource);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ReleaseFrameFn(nint self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void CopyResourceFn(nint self, nint destination, nint source);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int MapFn(nint self, nint resource, uint subresource, int type, uint flags, out Mapped mapped);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void UnmapFn(nint self, nint resource, uint subresource);

    [LibraryImport("d3d11.dll")]
    private static partial int D3D11CreateDevice(nint adapter, int driverType, nint software, uint flags, nint levels, uint count, uint sdk, out nint device, out int level, out nint context);
}