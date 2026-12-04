using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Godot;

/// <summary>
/// The parts of Windows Media Foundation that <see cref="VideoBackground"/> uses to decode video. Interface methods are
/// listed in the order Windows defines them; the ones not used are placeholders that keep that order.
/// </summary>
[SupportedOSPlatform("windows")]
internal static partial class MediaFoundation
{
    public const uint MF_VERSION = 0x0002_0070;
    public const uint MF_SOURCE_READER_FIRST_VIDEO_STREAM = 0xFFFF_FFFC;
    public const uint MF_SOURCE_READER_ALL_STREAMS = 0xFFFF_FFFE;
    public const uint MF_SOURCE_READERF_ERROR = 0x1;
    public const uint MF_SOURCE_READERF_ENDOFSTREAM = 0x2;
    public const uint MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED = 0x20;
    public const ushort VT_I8 = 20;

    public static readonly Guid MF_MT_MAJOR_TYPE = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    public static readonly Guid MF_MT_SUBTYPE = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    public static readonly Guid MF_MT_FRAME_SIZE = new("1652c33d-d6b2-4012-b834-72030849a37d");
    public static readonly Guid MF_MT_DEFAULT_STRIDE = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    public static readonly Guid MFMEDIATYPE_VIDEO = new("73646976-0000-0010-8000-00aa00389b71");
    public static readonly Guid MFVIDEOFORMAT_RGB32 = new("00000016-0000-0010-8000-00aa00389b71");
    public static readonly Guid MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING = new("0f81da2c-b537-4672-a8b2-a681b17307a3");

    [DllImport("mfplat.dll", ExactSpelling = true)]
    public static extern int MFStartup(uint version, uint flags);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    public static extern int MFShutdown();

    [DllImport("mfplat.dll", ExactSpelling = true)]
    public static extern int MFCreateAttributes(out IMFAttributes attributes, uint initialSize);

    [DllImport("mfplat.dll", ExactSpelling = true)]
    public static extern int MFCreateMediaType(out IMFMediaType mediaType);

    [DllImport("mfreadwrite.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    public static extern int MFCreateSourceReaderFromURL(string url, IMFAttributes attributes, out IMFSourceReader reader);

    public static void Check(int result)
    {
        if (result < 0)
        {
            Marshal.ThrowExceptionForHR(result);
        }
    }

    public static Vector2I GetSize(IMFMediaType type)
    {
        Check(type.GetUINT64(MF_MT_FRAME_SIZE, out ulong size));

        return new((int)(size >> 32), (int)(size & 0xFFFF_FFFF));
    }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    public struct PropVariant
    {
        [FieldOffset(0)]
        public ushort Type;

        [FieldOffset(8)]
        public long Value;
    }

    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFAttributes
    {
        void GetItem();
        void GetItemType();
        void CompareItem();
        void Compare();

        [PreserveSig]
        int GetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, out uint value);

        [PreserveSig]
        int GetUINT64([MarshalAs(UnmanagedType.LPStruct)] Guid key, out ulong value);

        void GetDouble();
        void GetGUID();
        void GetStringLength();
        void GetString();
        void GetAllocatedString();
        void GetBlobSize();
        void GetBlob();
        void GetAllocatedBlob();
        void GetUnknown();
        void SetItem();
        void DeleteItem();
        void DeleteAllItems();
        void SetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, uint value);
        void SetUINT64([MarshalAs(UnmanagedType.LPStruct)] Guid key, ulong value);
        void SetDouble();
        void SetGUID([MarshalAs(UnmanagedType.LPStruct)] Guid key, [MarshalAs(UnmanagedType.LPStruct)] Guid value);
        void SetString();
        void SetBlob();
        void SetUnknown();
        void LockStore();
        void UnlockStore();
        void GetCount();
        void GetItemByIndex();
        void CopyAllItems();
    }

    [ComImport, Guid("44ae0fa8-ea31-4109-8d2e-4cae4997c555"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFMediaType
    {
        void GetItem();
        void GetItemType();
        void CompareItem();
        void Compare();

        [PreserveSig]
        int GetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, out uint value);

        [PreserveSig]
        int GetUINT64([MarshalAs(UnmanagedType.LPStruct)] Guid key, out ulong value);

        void GetDouble();
        void GetGUID();
        void GetStringLength();
        void GetString();
        void GetAllocatedString();
        void GetBlobSize();
        void GetBlob();
        void GetAllocatedBlob();
        void GetUnknown();
        void SetItem();
        void DeleteItem();
        void DeleteAllItems();
        void SetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, uint value);
        void SetUINT64([MarshalAs(UnmanagedType.LPStruct)] Guid key, ulong value);
        void SetDouble();
        void SetGUID([MarshalAs(UnmanagedType.LPStruct)] Guid key, [MarshalAs(UnmanagedType.LPStruct)] Guid value);
        void SetString();
        void SetBlob();
        void SetUnknown();
        void LockStore();
        void UnlockStore();
        void GetCount();
        void GetItemByIndex();
        void CopyAllItems();

        void GetMajorType();
        void IsCompressedFormat();
        void IsEqual();
        void GetRepresentation();
        void FreeRepresentation();
    }

    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFSample
    {
        void GetItem();
        void GetItemType();
        void CompareItem();
        void Compare();
        void GetUINT32();
        void GetUINT64();
        void GetDouble();
        void GetGUID();
        void GetStringLength();
        void GetString();
        void GetAllocatedString();
        void GetBlobSize();
        void GetBlob();
        void GetAllocatedBlob();
        void GetUnknown();
        void SetItem();
        void DeleteItem();
        void DeleteAllItems();
        void SetUINT32();
        void SetUINT64();
        void SetDouble();
        void SetGUID();
        void SetString();
        void SetBlob();
        void SetUnknown();
        void LockStore();
        void UnlockStore();
        void GetCount();
        void GetItemByIndex();
        void CopyAllItems();

        void GetSampleFlags();
        void SetSampleFlags();
        void GetSampleTime();
        void SetSampleTime();
        void GetSampleDuration();
        void SetSampleDuration();
        void GetBufferCount();
        void GetBufferByIndex();
        void ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
        void AddBuffer();
        void RemoveBufferByIndex();
        void RemoveAllBuffers();
        void GetTotalLength();
        void CopyToBuffer();
    }

    [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFMediaBuffer
    {
        void Lock(out IntPtr buffer, out int maxLength, out int currentLength);
        void Unlock();
        void GetCurrentLength();
        void SetCurrentLength();
        void GetMaxLength();
    }

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFSourceReader
    {
        void GetStreamSelection();
        void SetStreamSelection(uint streamIndex, [MarshalAs(UnmanagedType.Bool)] bool selected);
        void GetNativeMediaType(uint streamIndex, uint mediaTypeIndex, out IMFMediaType mediaType);
        void GetCurrentMediaType(uint streamIndex, out IMFMediaType mediaType);

        [PreserveSig]
        int SetCurrentMediaType(uint streamIndex, IntPtr reserved, IMFMediaType mediaType);

        void SetCurrentPosition([MarshalAs(UnmanagedType.LPStruct)] Guid timeFormat, ref PropVariant position);
        void ReadSample(
            uint streamIndex,
            uint controlFlags,
            out uint actualStreamIndex,
            out uint streamFlags,
            out long timestamp,
            out IMFSample sample
        );
        void Flush();
        void GetServiceForStream();
        void GetPresentationAttribute();
    }
}
