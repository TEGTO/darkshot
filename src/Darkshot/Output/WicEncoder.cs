using Darkshot.Settings;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Imaging;
using Windows.Win32.System.Com;
using Windows.Win32.System.Com.StructuredStorage;
using Windows.Win32.System.Variant;

namespace Darkshot.Output;

// Encodes with the codecs built into Windows (WIC): no image library in the exe.
internal static unsafe class WicEncoder
{
    public static byte[] Encode(RasterImage image, ImageFormat format, int jpegQuality)
    {
        IWICImagingFactory* factory = null;
        IStream* stream = null;
        IWICBitmapEncoder* encoder = null;
        IWICBitmapFrameEncode* frame = null;
        IPropertyBag2* options = null;
        IWICBitmap* bitmap = null;
        try
        {
            var clsid = PInvoke.CLSID_WICImagingFactory;
            var iid = IWICImagingFactory.IID_Guid;
            PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&factory).ThrowOnFailure();
            PInvoke.CreateStreamOnHGlobal(HGLOBAL.Null, true, &stream).ThrowOnFailure();

            var container = ContainerFormat(format);
            encoder = factory->CreateEncoder(&container, null);
            encoder->Initialize(stream, WICBitmapEncoderCacheOption.WICBitmapEncoderNoCache);
            encoder->CreateNewFrame(&frame, &options);
            if (format == ImageFormat.Jpeg)
            {
                SetJpegQuality(options, jpegQuality);
            }

            frame->Initialize(options);
            frame->SetSize((uint)image.Width, (uint)image.Height);
            // 24bpp: screenshots have no meaningful alpha, and JPEG/BMP readers handle 24bpp best. WriteSource converts.
            var pixelFormat = PInvoke.GUID_WICPixelFormat24bppBGR;
            frame->SetPixelFormat(&pixelFormat);

            var sourceFormat = PInvoke.GUID_WICPixelFormat32bppBGR;
            var stride = (uint)image.Width * 4;
            fixed (uint* pixels = image.Pixels)
            {
                factory->CreateBitmapFromMemory((uint)image.Width, (uint)image.Height, &sourceFormat, stride,
                    stride * (uint)image.Height, (byte*)pixels, &bitmap);
            }

            frame->WriteSource((IWICBitmapSource*)bitmap, null);
            frame->Commit();
            encoder->Commit();
            return ReadAll(stream);
        }
        finally
        {
            Release(bitmap);
            Release(options);
            Release(frame);
            Release(encoder);
            Release(stream);
            Release(factory);
        }
    }

    private static Guid ContainerFormat(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => PInvoke.GUID_ContainerFormatJpeg,
        ImageFormat.Bmp => PInvoke.GUID_ContainerFormatBmp,
        _ => PInvoke.GUID_ContainerFormatPng,
    };

    private static void SetJpegQuality(IPropertyBag2* options, int quality)
    {
        fixed (char* name = "ImageQuality")
        {
            var property = new PROPBAG2 { pstrName = name };
            var value = default(VARIANT);
            value.vt = VARENUM.VT_R4;
            value.fltVal = Math.Clamp(quality, 1, 100) / 100f;
            options->Write(1, &property, &value);
        }
    }

    private static byte[] ReadAll(IStream* stream)
    {
        ulong length;
        // The BMP encoder seeks back to patch its header, so the current position is not the length.
        stream->Seek(0, SeekOrigin.End, &length);
        HGLOBAL memory;
        PInvoke.GetHGlobalFromStream(stream, &memory).ThrowOnFailure();
        var data = PInvoke.GlobalLock(memory);
        try
        {
            return new ReadOnlySpan<byte>(data, (int)length).ToArray();
        }
        finally
        {
            PInvoke.GlobalUnlock(memory);
        }
    }

    private static void Release<T>(T* com)
        where T : unmanaged
    {
        if (com is not null)
        {
            ((IUnknown*)com)->Release();
        }
    }
}