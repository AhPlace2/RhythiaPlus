using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

/// <summary>
/// Looks into a video file before it is played. The video decoder crashes the game on a file without a picture it can
/// decode, such as a song renamed to .mp4, so those have to be turned away first. It also does not say when a frame is
/// shown; that is read here for .mp4, .mov, .mkv and .webm files, so videos with a changing frame rate stay in time.
/// </summary>
public static class VideoFile
{
    private const int max_index_bytes = 64 * 1024 * 1024;
    private const int max_frames = 5_000_000;

    /// <summary>
    /// Where AVI and WMV files describe their streams: at the start
    /// </summary>
    private const int header_bytes = 1024 * 1024;

    private static readonly string[] mp4_codecs =
    [
        "avc1",
        "avc3",
        "hvc1",
        "hev1",
        "dvh1",
        "dvhe",
        "vp08",
        "vp09",
        "av01",
        "mp4v",
        "apcn",
        "apch",
        "apcs",
        "apco",
        "ap4h",
        "ap4x",
    ];

    private static readonly string[] matroska_codecs =
    [
        "V_MPEG4/ISO/AVC",
        "V_MPEGH/ISO/HEVC",
        "V_VP8",
        "V_VP9",
        "V_AV1",
        "V_MPEG4/ISO/ASP",
        "V_MPEG4/ISO/SP",
        "V_THEORA",
    ];

    private static readonly string[] avi_codecs = ["H264", "X264", "AVC1", "HEVC", "XVID", "DIVX", "DX50", "MP4V", "FMP4", "MJPG"];
    private static readonly string[] wmv_codecs = ["WMV1", "WMV2", "WMV3", "WVC1"];

    private static readonly byte[] ebml = [0x1A, 0x45, 0xDF, 0xA3];
    private static readonly byte[] asf = [0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11];
    private static readonly byte[] asf_video_stream =
    [
        0xC0,
        0xEF,
        0x19,
        0xBC,
        0x4D,
        0x5B,
        0xCF,
        0x11,
        0xA8,
        0xFD,
        0x00,
        0x80,
        0x5F,
        0x5C,
        0x44,
        0x2B,
    ];

    /// <summary>
    /// Checks that the file at <paramref name="path"/> has a video the decoder can play, and throws when it has not.
    /// Returns when each frame is shown, in seconds and in order, or null when the file does not say: then every frame
    /// is shown equally long.
    /// </summary>
    public static double[] Check(string path)
    {
        using FileStream file = File.OpenRead(path);
        byte[] header = new byte[(int)Math.Min(file.Length, header_bytes)];
        file.ReadExactly(header);

        if (startsWith(header, ebml))
        {
            return checkMatroska(file);
        }

        if (startsWith(header, asf))
        {
            require(contains(header, asf_video_stream) && wmv_codecs.Any(codec => contains(header, Encoding.ASCII.GetBytes(codec))));
            return null;
        }

        if (startsWith(header, "RIFF"u8))
        {
            int stream = header.AsSpan().IndexOf("vids"u8);
            require(stream >= 0 && stream + 8 <= header.Length && avi_codecs.Contains(text(header.AsSpan(stream + 4, 4)).ToUpperInvariant()));
            return null;
        }

        return checkMp4(file);
    }

    /// <summary>
    /// Matroska and WebM files are elements in elements: an id, a size and the content. The ones that only hold others are
    /// walked into rather than skipped, which also works for recordings, whose sizes are left open.
    /// </summary>
    private static double[] checkMatroska(FileStream file)
    {
        var times = new List<double>();
        double scale = 1_000_000;
        ulong cluster = 0;
        ulong track = 0;
        bool isVideo = false;
        bool playable = false;
        ulong video = 0;
        byte[] content = new byte[64];
        file.Position = 0;

        while (file.Position < file.Length)
        {
            ulong id = readMatroskaNumber(file, true);
            ulong size = readMatroskaNumber(file, false);

            // Segment, Info, Tracks, Cluster, BlockGroup
            if (id is 0x18538067 or 0x1549A966 or 0x1654AE6B or 0x1F43B675 or 0xA0)
            {
                continue;
            }

            // TrackEntry
            if (id == 0xAE)
            {
                track = 0;
                isVideo = false;
                playable = false;
                continue;
            }

            long end = file.Position + (long)Math.Min(size, long.MaxValue / 2);

            if (id == 0 || end > file.Length)
            {
                // Cut off: what came before still plays
                break;
            }

            int length = (int)Math.Min(size, (ulong)content.Length);

            if (id is 0x2AD7B1 or 0xE7 or 0xD7 or 0x83 or 0x86 or 0xA3 or 0xA1)
            {
                file.ReadExactly(content, 0, length);
            }

            switch (id)
            {
                case 0x2AD7B1:
                    scale = wholeNumber(content, length);
                    break;
                case 0xE7:
                    cluster = wholeNumber(content, length);
                    break;
                case 0xD7:
                    track = wholeNumber(content, length);
                    break;
                case 0x83:
                    isVideo = wholeNumber(content, length) == 1;
                    break;
                case 0x86:
                    playable = matroska_codecs.Contains(text(content.AsSpan(0, length)).TrimEnd('\0'));
                    break;
                case 0xA3 or 0xA1 when length >= 4 && (content[0] & 0x80) != 0 && (ulong)(content[0] & 0x7F) == video:
                    // The flag for a frame that only others refer to
                    if ((content[3] & 0x08) == 0)
                    {
                        require(times.Count < max_frames);
                        times.Add(((long)cluster + BinaryPrimitives.ReadInt16BigEndian(content.AsSpan(1))) * scale / 1_000_000_000);
                    }

                    break;
            }

            // The decoder plays the last video in a file
            if (isVideo && playable && track > 0)
            {
                video = track;
            }

            file.Position = end;
        }

        require(video > 0);
        times.Sort();

        return times.Count > 0 ? [.. times] : null;
    }

    /// <summary>
    /// A number as long as its first byte says. Ids keep the bits that say so; a size with all bits set is open.
    /// </summary>
    private static ulong readMatroskaNumber(FileStream file, bool id)
    {
        int first = file.ReadByte();

        if (first <= 0)
        {
            return 0;
        }

        int extra = System.Numerics.BitOperations.LeadingZeroCount((uint)first) - 24;
        ulong value = (ulong)(id ? first : first & (0x7F >> extra));

        for (int i = 0; i < extra; i++)
        {
            value = value << 8 | (byte)file.ReadByte();
        }

        return !id && value == (1UL << (7 * (extra + 1))) - 1 ? ulong.MaxValue : value;
    }

    private static ulong wholeNumber(byte[] data, int length)
    {
        ulong value = 0;

        for (int i = 0; i < Math.Min(length, 8); i++)
        {
            value = value << 8 | data[i];
        }

        return value;
    }

    private static double[] checkMp4(FileStream file)
    {
        byte[] index = readIndex(file);
        double[] times = null;
        bool found = false;
        uint movieScale = 0;

        foreach ((string name, Range range) in boxes(index, 0, index.Length))
        {
            ReadOnlySpan<byte> box = index.AsSpan(range);

            if (name == "mvhd")
            {
                movieScale = number(box, box[0] == 1 ? 20 : 12);
            }
            else if (name == "trak" && readTrack(index, range, movieScale, out double[] trackTimes))
            {
                // The decoder plays the last video in a file
                found = true;
                times = trackTimes;
            }
        }

        require(found);

        return times;
    }

    /// <summary>
    /// The part of an .mp4 file that lists its tracks and frames, which can be at either end
    /// </summary>
    private static byte[] readIndex(FileStream file)
    {
        long position = 0;
        byte[] start = new byte[16];

        while (position + 8 <= file.Length)
        {
            file.Position = position;
            file.ReadExactly(start, 0, (int)Math.Min(16, file.Length - position));
            long size = number(start, 0);
            int head = 8;

            if (size == 1)
            {
                size = BinaryPrimitives.ReadInt64BigEndian(start.AsSpan(8));
                head = 16;
            }
            else if (size == 0)
            {
                size = file.Length - position;
            }

            if (size < head || size > file.Length - position)
            {
                break;
            }

            if (text(start.AsSpan(4, 4)) == "moov")
            {
                require(size <= max_index_bytes);
                byte[] index = new byte[size - head];
                file.Position = position + head;
                file.ReadExactly(index);

                return index;
            }

            position += size;
        }

        throw new InvalidDataException("the file is not a video, or is incomplete");
    }

    private static bool readTrack(byte[] data, Range track, uint movieScale, out double[] times)
    {
        var parts = new Dictionary<string, Range>();
        collect(data, track, parts);
        times = null;

        if (
            !parts.TryGetValue("hdlr", out Range handler)
            || text(data.AsSpan(handler).Slice(8, 4)) != "vide"
            || !parts.TryGetValue("stsd", out Range formats)
            || !mp4_codecs.Contains(text(data.AsSpan(formats).Slice(12, 4)))
        )
        {
            return false;
        }

        if (parts.TryGetValue("mdhd", out Range media) && parts.TryGetValue("stts", out Range durations))
        {
            ReadOnlySpan<byte> box = data.AsSpan(media);
            uint scale = number(box, box[0] == 1 ? 20 : 12);
            times = readTimes(
                data.AsSpan(durations),
                parts.TryGetValue("ctts", out Range offsets) ? data.AsSpan(offsets) : [],
                parts.TryGetValue("elst", out Range edits) ? data.AsSpan(edits) : [],
                scale,
                movieScale
            );
        }

        return true;
    }

    private static void collect(byte[] data, Range range, Dictionary<string, Range> parts)
    {
        foreach ((string name, Range content) in boxes(data, range.Start.Value, range.End.Value))
        {
            if (name is "mdia" or "minf" or "stbl" or "edts")
            {
                collect(data, content, parts);
            }
            else
            {
                // QuickTime files have a second "hdlr", for where the data is, after the track's own
                parts.TryAdd(name, content);
            }
        }
    }

    /// <summary>
    /// When each frame is shown, in order. Frames are stored in the order they are decoded, with how long each lasts
    /// and how much later than that it is shown.
    /// </summary>
    private static double[] readTimes(ReadOnlySpan<byte> durations, ReadOnlySpan<byte> offsets, ReadOnlySpan<byte> edits, uint scale, uint movieScale)
    {
        if (scale == 0 || !readEdits(edits, scale, movieScale, out long start, out long end, out double delay))
        {
            return null;
        }

        var shown = new List<long>();
        long time = 0;

        for (int i = 0, entries = (int)number(durations, 4); i < entries; i++)
        {
            uint count = number(durations, 8 + i * 8);
            uint duration = number(durations, 12 + i * 8);
            require(count <= max_frames - shown.Count);

            for (uint frame = 0; frame < count; frame++)
            {
                shown.Add(time);
                time += duration;
            }
        }

        if (!offsets.IsEmpty)
        {
            int frame = 0;

            for (int i = 0, entries = (int)number(offsets, 4); i < entries; i++)
            {
                uint count = number(offsets, 8 + i * 8);
                int offset = (int)number(offsets, 12 + i * 8);

                for (uint n = 0; n < count && frame < shown.Count; n++)
                {
                    shown[frame++] += offset;
                }
            }
        }

        shown.Sort();

        double[] times = [.. shown.Where(value => value >= start && value < end).Select(value => delay + (value - start) / (double)scale)];

        // Files in fragments list their frames elsewhere
        return times.Length > 0 ? times : null;
    }

    /// <summary>
    /// The part of the track that is shown, and how long after the start. False for a track cut into several parts.
    /// </summary>
    private static bool readEdits(ReadOnlySpan<byte> edits, uint scale, uint movieScale, out long start, out long end, out double delay)
    {
        start = 0;
        end = long.MaxValue;
        delay = 0;

        if (edits.IsEmpty)
        {
            return true;
        }

        bool wide = edits[0] == 1;
        int size = wide ? 20 : 12;
        int parts = 0;

        for (int i = 0, entries = (int)number(edits, 4); i < entries; i++)
        {
            ReadOnlySpan<byte> edit = edits.Slice(8 + i * size, size);
            long duration = wide ? BinaryPrimitives.ReadInt64BigEndian(edit) : number(edit, 0);
            long from = wide ? BinaryPrimitives.ReadInt64BigEndian(edit[8..]) : (int)number(edit, 4);

            if (from < 0)
            {
                delay += movieScale > 0 ? duration / (double)movieScale : 0;
                continue;
            }

            parts++;
            start = from;
            end = duration > 0 && movieScale > 0 ? from + (long)Math.Ceiling(duration * (double)scale / movieScale) : long.MaxValue;
        }

        return parts <= 1;
    }

    private static List<(string Name, Range Content)> boxes(byte[] data, int start, int end)
    {
        var found = new List<(string, Range)>();

        while (start + 8 <= end)
        {
            long size = number(data, start);

            if (size == 0)
            {
                size = end - start;
            }

            if (size < 8 || size > end - start)
            {
                break;
            }

            found.Add((text(data.AsSpan(start + 4, 4)), (start + 8)..(start + (int)size)));
            start += (int)size;
        }

        return found;
    }

    private static uint number(ReadOnlySpan<byte> data, int position) => BinaryPrimitives.ReadUInt32BigEndian(data[position..]);

    private static string text(ReadOnlySpan<byte> data) => Encoding.Latin1.GetString(data);

    private static bool startsWith(byte[] data, ReadOnlySpan<byte> start) => data.AsSpan().StartsWith(start);

    private static bool contains(byte[] data, byte[] part) => data.AsSpan().IndexOf(part) >= 0;

    private static void require(bool playable)
    {
        if (!playable)
        {
            throw new InvalidDataException("the file has no video in a format that can be played");
        }
    }
}
