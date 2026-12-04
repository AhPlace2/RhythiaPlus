using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using Godot;

/// <summary>
/// Plays a skin's background video (mp4, mov) as a texture, looping and without sound. Godot itself only plays Ogg
/// Theora, so this uses the video decoder built into Windows (Media Foundation), which reads H.264 and, with the free
/// extensions from the Microsoft Store, HEVC and VP9. Frames are decoded on their own thread and shown at their own
/// pace; large videos are scaled down while decoding.
/// </summary>
public sealed class VideoBackground : IDisposable
{
    /// <summary>
    /// Largest frame shown; bigger videos are scaled down to fit
    /// </summary>
    private static readonly Vector2I max_size = new(1920, 1080);

    public ImageTexture Texture { get; private set; }

    public Vector2I Size { get; private set; }

    // Every video playing, so the ones playing from a skin folder can be stopped before the folder is replaced
    private static readonly Lock open_lock = new();
    private static readonly List<VideoBackground> open_videos = [];

    private readonly string path;
    private readonly ManualResetEventSlim firstFrame = new();
    private readonly Lock frameLock = new();

    // Frame buffers not in use, filled again instead of new ones: at most one is being decoded, one waits and one is
    // being shown, so two spares are always enough
    private readonly Stack<byte[]> spares = new();
    private Thread thread;
    private volatile bool stopping;
    private byte[] pending;
    private Vector2I pendingSize;
    private Image image;
    private volatile string error;
    private bool errorLogged;

    private VideoBackground(string path)
    {
        this.path = path;
    }

    /// <summary>
    /// True where background videos can play
    /// </summary>
    public static bool Supported => OperatingSystem.IsWindows();

    /// <summary>
    /// Starts playing the video at <paramref name="path"/>. Returns null, after logging why, when it cannot be played.
    /// </summary>
    public static VideoBackground Open(string path)
    {
        if (!Supported || !System.IO.File.Exists(path))
        {
            return null;
        }

        var video = new VideoBackground(path);
        video.thread = new Thread(video.run) { IsBackground = true, Name = "Background video" };

        lock (open_lock)
        {
            open_videos.Add(video);
        }

        video.thread.Start();

        // The first frame says how large the video is
        if (!video.firstFrame.Wait(TimeSpan.FromSeconds(5)) || video.error != null)
        {
            Logger.Error($"Cannot play background video {path}: {video.error ?? "no frame in 5 seconds"}");
            video.Dispose();
            return null;
        }

        video.Update();

        return video;
    }

    /// <summary>
    /// Shows the newest decoded frame. Call every frame on the main thread.
    /// </summary>
    public void Update()
    {
        byte[] frame;
        Vector2I size;

        lock (frameLock)
        {
            frame = pending;
            size = pendingSize;
            pending = null;
        }

        // Decoding errors after the first frame have no one else to report them; the last frame stays
        if (error != null && !errorLogged)
        {
            errorLogged = true;
            Logger.Error($"Background video {path} stopped: {error}");
        }

        if (frame == null)
        {
            return;
        }

        Size = size;

        if (image == null || image.GetWidth() != size.X || image.GetHeight() != size.Y)
        {
            // First frame, or the video's frame size changed; the texture stays the same object for whoever shows it
            image = Image.CreateFromData(size.X, size.Y, false, Image.Format.Rgba8, frame);

            if (Texture == null)
            {
                Texture = ImageTexture.CreateFromImage(image);
            }
            else
            {
                Texture.SetImage(image);
            }
        }
        else
        {
            image.SetData(size.X, size.Y, false, Image.Format.Rgba8, frame);
            Texture.Update(image);
        }

        lock (frameLock)
        {
            recycle(frame);
        }
    }

    /// <summary>
    /// True once the video stopped playing: disposed, or stopped by <see cref="CloseFolder"/>. It keeps showing its last
    /// frame; open it again to play it again.
    /// </summary>
    public bool Closed => stopping;

    public void Dispose()
    {
        stop();
        firstFrame.Dispose();
    }

    /// <summary>
    /// Stops every video playing from inside <paramref name="folder"/>, so the folder's files can be deleted or replaced.
    /// Safe to call from any thread.
    /// </summary>
    public static void CloseFolder(string folder)
    {
        string prefix =
            System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(folder)) + System.IO.Path.DirectorySeparatorChar;
        VideoBackground[] inside;

        lock (open_lock)
        {
            inside = [.. open_videos.Where(video => System.IO.Path.GetFullPath(video.path).StartsWith(prefix, StringComparison.OrdinalIgnoreCase))];
        }

        foreach (VideoBackground video in inside)
        {
            video.stop();
        }
    }

    /// <summary>
    /// Stops decoding, which closes the video file. The texture keeps the last frame.
    /// </summary>
    private void stop()
    {
        stopping = true;

        lock (open_lock)
        {
            open_videos.Remove(this);
        }

        thread?.Join(TimeSpan.FromSeconds(2));
    }

    private void run()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            decode();
        }
        catch (Exception exception)
        {
            error ??= exception.Message;
        }
        finally
        {
            if (!firstFrame.IsSet)
            {
                error ??= "the video has no frames";
                firstFrame.Set();
            }
        }
    }

    [SupportedOSPlatform("windows")]
    private void decode()
    {
        MediaFoundation.Check(MediaFoundation.MFStartup(MediaFoundation.MF_VERSION, 0));

        try
        {
            MediaFoundation.IMFAttributes attributes = null;
            MediaFoundation.IMFSourceReader reader = null;

            try
            {
                MediaFoundation.Check(MediaFoundation.MFCreateAttributes(out attributes, 1));
                // Lets the reader convert to RGB and scale
                attributes.SetUINT32(MediaFoundation.MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING, 1);
                MediaFoundation.Check(MediaFoundation.MFCreateSourceReaderFromURL(path, attributes, out reader));

                play(reader);
            }
            finally
            {
                // Also when opening failed, so nothing is left for the garbage collector after Media Foundation shut down
                if (reader != null)
                {
                    Marshal.ReleaseComObject(reader);
                }

                if (attributes != null)
                {
                    Marshal.ReleaseComObject(attributes);
                }
            }
        }
        finally
        {
            MediaFoundation.MFShutdown();
        }
    }

    [SupportedOSPlatform("windows")]
    private void play(MediaFoundation.IMFSourceReader reader)
    {
        const uint video_stream = MediaFoundation.MF_SOURCE_READER_FIRST_VIDEO_STREAM;

        reader.SetStreamSelection(MediaFoundation.MF_SOURCE_READER_ALL_STREAMS, false);
        reader.SetStreamSelection(video_stream, true);

        reader.GetNativeMediaType(video_stream, 0, out MediaFoundation.IMFMediaType native);
        Vector2I nativeSize;

        try
        {
            nativeSize = MediaFoundation.GetSize(native);
        }
        finally
        {
            Marshal.ReleaseComObject(native);
        }

        Vector2I wanted = fit(nativeSize);

        if (!setOutput(reader, wanted) && !setOutput(reader, nativeSize))
        {
            throw new InvalidOperationException("the video format is not supported (a codec may be missing)");
        }

        (Vector2I size, int stride) = currentFormat(reader);
        long clockStart = System.Diagnostics.Stopwatch.GetTimestamp();
        long loopOffset = 0;
        long lastTime = 0;

        while (!stopping)
        {
            reader.ReadSample(video_stream, 0, out _, out uint flags, out long time, out MediaFoundation.IMFSample sample);
            byte[] frame;

            try
            {
                // The reader gives nothing more after an error; reading on would only spin
                if ((flags & MediaFoundation.MF_SOURCE_READERF_ERROR) != 0)
                {
                    throw new InvalidOperationException("the video could not be decoded any further");
                }

                if ((flags & MediaFoundation.MF_SOURCE_READERF_ENDOFSTREAM) != 0)
                {
                    // Loop: start again from the beginning, after the last frame's time
                    var start = new MediaFoundation.PropVariant { Type = MediaFoundation.VT_I8, Value = 0 };
                    reader.SetCurrentPosition(Guid.Empty, ref start);
                    loopOffset += Math.Max(lastTime, 1);
                    continue;
                }

                // The decoder's output changed, for example its frame size; this sample already has the new format
                if ((flags & MediaFoundation.MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED) != 0)
                {
                    (size, stride) = currentFormat(reader);
                }

                if (sample == null)
                {
                    continue;
                }

                frame = takeBuffer(size);
                copyFrame(sample, frame, size, stride);
            }
            finally
            {
                if (sample != null)
                {
                    Marshal.ReleaseComObject(sample);
                }
            }

            lastTime = time;

            // Wait until the frame is due, in 100 ns units like the video's timestamps
            long due = loopOffset + time;
            long elapsed = (System.Diagnostics.Stopwatch.GetTimestamp() - clockStart) * 10_000_000 / System.Diagnostics.Stopwatch.Frequency;

            if (due > elapsed && firstFrame.IsSet)
            {
                Thread.Sleep((int)Math.Min((due - elapsed) / 10_000, 1000));
            }

            lock (frameLock)
            {
                // A frame the main thread did not take in time is filled again later, not left to the garbage collector
                recycle(pending);
                pending = frame;
                pendingSize = size;
            }

            if (!firstFrame.IsSet)
            {
                firstFrame.Set();
            }
        }
    }

    /// <summary>
    /// The size and row stride of the frames the reader gives now
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static (Vector2I Size, int Stride) currentFormat(MediaFoundation.IMFSourceReader reader)
    {
        reader.GetCurrentMediaType(MediaFoundation.MF_SOURCE_READER_FIRST_VIDEO_STREAM, out MediaFoundation.IMFMediaType current);

        try
        {
            Vector2I size = MediaFoundation.GetSize(current);
            int stride = current.GetUINT32(MediaFoundation.MF_MT_DEFAULT_STRIDE, out uint defaultStride) == 0 ? (int)defaultStride : size.X * 4;

            return (size, stride);
        }
        finally
        {
            Marshal.ReleaseComObject(current);
        }
    }

    private byte[] takeBuffer(Vector2I size)
    {
        int length = size.X * size.Y * 4;

        lock (frameLock)
        {
            // Buffers of an earlier frame size are dropped
            while (spares.Count > 0)
            {
                byte[] buffer = spares.Pop();

                if (buffer.Length == length)
                {
                    return buffer;
                }
            }
        }

        return new byte[length];
    }

    /// <summary>
    /// Keeps a frame buffer to fill again. Call with <see cref="frameLock"/> held.
    /// </summary>
    private void recycle(byte[] buffer)
    {
        if (buffer != null && spares.Count < 2)
        {
            spares.Push(buffer);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void copyFrame(MediaFoundation.IMFSample sample, byte[] frame, Vector2I size, int stride)
    {
        sample.ConvertToContiguousBuffer(out MediaFoundation.IMFMediaBuffer buffer);

        try
        {
            buffer.Lock(out IntPtr data, out _, out int length);

            try
            {
                int row = size.X * 4;
                int absoluteStride = Math.Abs(stride);

                for (int y = 0; y < size.Y; y++)
                {
                    // A negative stride means the rows are stored bottom up
                    int source = (stride < 0 ? size.Y - 1 - y : y) * absoluteStride;

                    if (source + row > length)
                    {
                        break;
                    }

                    Marshal.Copy(data + source, frame, y * row, row);
                }
            }
            finally
            {
                buffer.Unlock();
            }
        }
        finally
        {
            Marshal.ReleaseComObject(buffer);
        }

        // Windows gives blue, green, red and an unused byte; Godot wants red, green, blue and alpha
        for (int i = 0; i < frame.Length; i += 4)
        {
            (frame[i], frame[i + 2]) = (frame[i + 2], frame[i]);
            frame[i + 3] = 255;
        }
    }

    [SupportedOSPlatform("windows")]
    private static bool setOutput(MediaFoundation.IMFSourceReader reader, Vector2I size)
    {
        MediaFoundation.Check(MediaFoundation.MFCreateMediaType(out MediaFoundation.IMFMediaType type));

        try
        {
            type.SetGUID(MediaFoundation.MF_MT_MAJOR_TYPE, MediaFoundation.MFMEDIATYPE_VIDEO);
            type.SetGUID(MediaFoundation.MF_MT_SUBTYPE, MediaFoundation.MFVIDEOFORMAT_RGB32);
            type.SetUINT64(MediaFoundation.MF_MT_FRAME_SIZE, ((ulong)(uint)size.X << 32) | (uint)size.Y);

            return reader.SetCurrentMediaType(MediaFoundation.MF_SOURCE_READER_FIRST_VIDEO_STREAM, IntPtr.Zero, type) >= 0;
        }
        finally
        {
            Marshal.ReleaseComObject(type);
        }
    }

    private static Vector2I fit(Vector2I size)
    {
        if (size.X <= max_size.X && size.Y <= max_size.Y)
        {
            return size;
        }

        float scale = Math.Min(max_size.X / (float)size.X, max_size.Y / (float)size.Y);

        // Even sizes, which video formats expect
        return new((int)(size.X * scale) & ~1, (int)(size.Y * scale) & ~1);
    }
}
