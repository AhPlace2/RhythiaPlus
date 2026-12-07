using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Godot;

/// <summary>
/// Plays a video without sound as a picture in the game: a skin's background video, which repeats, or a map's own
/// video, which follows the song. Godot itself only plays Ogg Theora, so this uses GDE GoZen, an add-on with the FFmpeg
/// decoders (see NOTICE.md); the project downloads it when it is built.
/// <para>
/// A few frames are decoded ahead on their own thread, so the game never waits for one. When the time jumps the video
/// jumps along, and when decoding cannot keep up frames are left out rather than falling behind. Frames are kept the way
/// videos store them, brightness and two smaller color pictures, and turned into colors by the shader that shows them
/// (see <see cref="SHADER_CODE"/>), which leaves less than half as much to send to the graphics card.
/// </para>
/// </summary>
public sealed class VideoBackground : IDisposable
{
    /// <summary>
    /// For shaders that show a video: <c>video_uv(uv)</c> is where a point is in the video's pictures, and
    /// <c>video_color(brightness, uv)</c> is its color there as the screen shows it (sRGB), with the brightness from
    /// <see cref="Texture"/>. <see cref="Apply"/> sets the rest.
    /// </summary>
    public const string SHADER_CODE = """
        uniform bool is_video = false;
        uniform sampler2D video_u : filter_linear, repeat_disable;
        uniform sampler2D video_v : filter_linear, repeat_disable;
        uniform vec4 video_colors = vec4(1.5748, 0.1873, 0.4681, 1.8556);
        uniform bool video_full_range = false;
        uniform int video_turns = 0;

        vec2 video_uv(vec2 uv) {
            // Phones store upright videos lying on their side
            if (video_turns == 1) {
                uv = vec2(uv.y, 1.0 - uv.x);
            } else if (video_turns == 2) {
                uv = 1.0 - uv;
            } else if (video_turns == 3) {
                uv = vec2(1.0 - uv.y, uv.x);
            }

            return uv;
        }

        vec3 video_color(float brightness, vec2 uv) {
            vec3 yuv = vec3(brightness, texture(video_u, uv).r, texture(video_v, uv).r);

            if (video_full_range) {
                yuv.yz -= 128.0 / 255.0;
            } else {
                yuv = (yuv - vec3(16.0, 128.0, 128.0) / 255.0) * vec3(255.0 / 219.0, 255.0 / 224.0, 255.0 / 224.0);
            }

            return clamp(vec3(
                yuv.x + yuv.z * video_colors.x,
                yuv.x - yuv.y * video_colors.y - yuv.z * video_colors.z,
                yuv.x + yuv.y * video_colors.w
            ), 0.0, 1.0);
        }
        """;

    private const string extension_path = "res://addons/gde_gozen/gozen.gdextension";

    /// <summary>
    /// Most pixels in a frame; larger videos are halved until they fit, which makes 4K 1080p
    /// </summary>
    private const int max_pixels = 5_000_000;

    private const int frames_ahead = 3;

    /// <summary>
    /// Seconds behind from where jumping is faster than decoding every frame in between
    /// </summary>
    private const double jump_seconds = 2;

    /// <summary>
    /// Frames left out in a row to catch up before one is shown anyway
    /// </summary>
    private const int max_left_out = 8;

    private static readonly StringName decoder_class = "GoZenVideo";
    private static readonly StringName next_frame = "next_frame";
    private static readonly StringName seek_frame = "seek_frame";
    private static readonly StringName get_y = "get_y_data";
    private static readonly StringName get_u = "get_u_data";
    private static readonly StringName get_v = "get_v_data";

    // Every video playing, so the ones playing from a folder can be stopped before the folder is replaced
    private static readonly Lock open_lock = new();
    private static readonly List<VideoBackground> open_videos = [];
    private static bool? supported;

    // Videos opened ahead of time or kept from the last game, for Open to take. Only used on the main thread
    private static readonly List<VideoBackground> prepared = [];

    private readonly string path;
    private readonly bool repeats;
    private readonly ManualResetEventSlim firstFrame = new();
    private readonly AutoResetEvent wake = new(false);
    private readonly Stopwatch clock = new();
    private Thread thread;
    private volatile bool stopping;
    private volatile string error;
    private bool errorLogged;

    // Shared with the decoding thread
    private readonly Lock frameLock = new();
    private readonly Queue<Frame> ready = new();
    private readonly Stack<Frame> spares = new();
    private double wanted;
    private double oldestTime;

    // Set by the decoding thread before the first frame, then only read
    private double[] times;
    private double frameSeconds;
    private int frameCount;
    private Vector4 colors;
    private bool fullRange;
    private int turns;
    private int halvings;

    private ImageTexture u;
    private ImageTexture v;

    private sealed class Frame
    {
        public readonly Image Y = new();
        public readonly Image U = new();
        public readonly Image V = new();

        /// <summary>
        /// When it is due, in seconds; counts on when the video repeats
        /// </summary>
        public double Time;

        /// <summary>
        /// The first frame after a jump, shown right away
        /// </summary>
        public bool Jumped;

        public void Free()
        {
            Y.Dispose();
            U.Dispose();
            V.Dispose();
        }
    }

    private VideoBackground(string path, bool repeats)
    {
        this.path = path;
        this.repeats = repeats;
    }

    /// <summary>
    /// The current frame's brightness, to show with a shader that has <see cref="SHADER_CODE"/>. Stays the same object.
    /// </summary>
    public ImageTexture Texture { get; private set; }

    /// <summary>
    /// The size to show the video at, with its own pixel shape and the right way up
    /// </summary>
    public Vector2 Size { get; private set; }

    /// <summary>
    /// Length in seconds, or infinity when the file does not say
    /// </summary>
    public double Length { get; private set; }

    /// <summary>
    /// When the frame on screen is due, in seconds
    /// </summary>
    public double ShownTime { get; private set; }

    /// <summary>
    /// Frames shown so far
    /// </summary>
    public int ShownFrames { get; private set; }

    /// <summary>
    /// True once the video stopped playing: disposed, or stopped by <see cref="CloseFolder"/>. It keeps showing its last
    /// frame; open it again to play it again.
    /// </summary>
    public bool Closed => stopping;

    /// <summary>
    /// True when the video decoder is there. Call on the main thread first.
    /// </summary>
    public static bool Supported => supported ??= loadDecoder();

    private static bool loadDecoder()
    {
        // Godot only loads add-ons its editor has seen, which it has not when the game is started right after building
        if (!ClassDB.ClassExists(decoder_class) && libraryExists())
        {
            GDExtensionManager.LoadExtension(extension_path);
        }

        bool loaded = ClassDB.ClassExists(decoder_class);

        if (!loaded)
        {
            Logger.Error("The video decoder is missing, so videos do not play");
        }

        return loaded;
    }

    /// <summary>
    /// False when the project was built without downloading the decoder. Exported games have the library next to the
    /// game, not where the project has it.
    /// </summary>
    private static bool libraryExists() =>
        !OS.HasFeature("editor")
        || DirAccess.GetFilesAt("res://addons/gde_gozen/bin").Any(file => file.StartsWith("libgozen.", StringComparison.Ordinal));

    /// <summary>
    /// Starts playing the video at <paramref name="path"/>: over and over, or following the time given to
    /// <see cref="Update(double)"/> when it does not repeat. Returns null, after logging why, when it cannot be played.
    /// </summary>
    public static VideoBackground Open(string path, bool repeats = true)
    {
        if (!System.IO.File.Exists(path) || !Supported)
        {
            return null;
        }

        VideoBackground video = findPrepared(path, repeats);

        if (video != null)
        {
            prepared.Remove(video);
        }
        else
        {
            video = start(path, repeats);
        }

        // Kept from the last game, so it already shows a frame
        if (video.Texture != null)
        {
            return video;
        }

        // The first frame says how large the video is
        if (!video.firstFrame.Wait(TimeSpan.FromSeconds(5)) || video.error != null)
        {
            Logger.Error($"Cannot play video {path}: {video.error ?? "no frame in 5 seconds"}");
            video.Dispose();
            return null;
        }

        video.show(video.takeDue(0));

        if (video.Texture == null)
        {
            Logger.Error($"Cannot play video {path}: {video.error}");
            video.Dispose();
            return null;
        }

        return video;
    }

    /// <summary>
    /// Starts opening a video that <see cref="Open"/> will be called for soon, so that it does not have to wait for it
    /// </summary>
    public static void Prepare(string path, bool repeats = true)
    {
        if (System.IO.File.Exists(path) && Supported && findPrepared(path, repeats) == null)
        {
            prepared.Add(start(path, repeats));
        }
    }

    /// <summary>
    /// Leaves this video open for the next <see cref="Open"/> of the same file
    /// </summary>
    public void Keep()
    {
        if (Closed || error != null)
        {
            Dispose();
        }
        else
        {
            prepared.Add(this);
        }
    }

    /// <summary>
    /// Closes the videos that were prepared or kept but not opened
    /// </summary>
    public static void ClosePrepared()
    {
        foreach (VideoBackground video in prepared)
        {
            video.Dispose();
        }

        prepared.Clear();
    }

    private static VideoBackground findPrepared(string path, bool repeats)
    {
        string fullPath = System.IO.Path.GetFullPath(path);

        return prepared.Find(video => video.path == fullPath && video.repeats == repeats && !video.Closed && video.error == null);
    }

    private static VideoBackground start(string path, bool repeats)
    {
        var video = new VideoBackground(System.IO.Path.GetFullPath(path), repeats);
        video.thread = new Thread(video.run) { IsBackground = true, Name = "Background video" };

        lock (open_lock)
        {
            open_videos.Add(video);
        }

        video.thread.Start();

        return video;
    }

    /// <summary>
    /// Shows the frame that is due in a video that repeats. Call every frame on the main thread.
    /// </summary>
    public void Update()
    {
        if (!clock.IsRunning)
        {
            clock.Start();
        }

        Update(clock.Elapsed.TotalSeconds);
    }

    /// <summary>
    /// Shows the frame for <paramref name="seconds"/> in the video. Call every frame on the main thread; the time may
    /// stand still, run at any speed and jump.
    /// </summary>
    public void Update(double seconds)
    {
        // Decoding errors after the first frame have no one else to report them; the last frame stays
        if (error != null && !errorLogged)
        {
            errorLogged = true;
            Logger.Error($"Video {path} stopped: {error}");
        }

        if (!stopping)
        {
            show(takeDue(seconds));
        }
    }

    /// <summary>
    /// Sets what a material whose shader has <see cref="SHADER_CODE"/> needs to show this video
    /// </summary>
    public void Apply(ShaderMaterial material)
    {
        material.SetShaderParameter("is_video", true);
        material.SetShaderParameter("video_u", u);
        material.SetShaderParameter("video_v", v);
        material.SetShaderParameter("video_colors", colors);
        material.SetShaderParameter("video_full_range", fullRange);
        material.SetShaderParameter("video_turns", turns);
    }

    public void Dispose()
    {
        stop();

        // Whoever shows the last frame keeps it; this only lets go of it here, without waiting for the garbage collector
        Texture?.Dispose();
        u?.Dispose();
        v?.Dispose();
    }

    /// <summary>
    /// Stops every video playing from inside <paramref name="folder"/>, so the folder's files can be deleted or replaced.
    /// Safe to call from any thread.
    /// </summary>
    public static void CloseFolder(string folder)
    {
        string prefix = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(folder)) + System.IO.Path.DirectorySeparatorChar;
        VideoBackground[] inside;

        lock (open_lock)
        {
            inside = [.. open_videos.Where(video => video.path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))];
        }

        foreach (VideoBackground video in inside)
        {
            video.stop();
        }
    }

    /// <summary>
    /// Stops decoding, which closes the video file. The textures keep the last frame.
    /// </summary>
    private void stop()
    {
        stopping = true;

        lock (open_lock)
        {
            open_videos.Remove(this);
        }

        wake.Set();
        thread?.Join(TimeSpan.FromSeconds(2));
    }

    /// <summary>
    /// The newest frame due at <paramref name="seconds"/>, or null when the one on screen still is
    /// </summary>
    private Frame takeDue(double seconds)
    {
        Frame due = null;

        lock (frameLock)
        {
            wanted = seconds;

            while (ready.TryPeek(out Frame next) && (next.Jumped || next.Time <= seconds))
            {
                if (due != null)
                {
                    spares.Push(due);
                }

                due = ready.Dequeue();
                oldestTime = due.Time;
            }
        }

        if (due != null)
        {
            wake.Set();
        }

        return due;
    }

    private void show(Frame frame)
    {
        if (frame == null)
        {
            return;
        }

        if (Texture == null)
        {
            Texture = ImageTexture.CreateFromImage(frame.Y);
            u = ImageTexture.CreateFromImage(frame.U);
            v = ImageTexture.CreateFromImage(frame.V);
        }
        else
        {
            Texture.Update(frame.Y);
            u.Update(frame.U);
            v.Update(frame.V);
        }

        ShownTime = frame.Time;
        ShownFrames++;

        lock (frameLock)
        {
            spares.Push(frame);
        }
    }

    private void run()
    {
        GodotObject decoder = null;

        try
        {
            times = VideoFile.Check(path);
            // The variant holds the decoder too: left to the garbage collector, it keeps the file open
            using Variant instance = ClassDB.Instantiate(decoder_class);
            decoder = instance.AsGodotObject();
            decoder.Call("open", path);

            // What "open" returns does not tell
            if (!decoder.Call("is_open").AsBool())
            {
                throw new InvalidOperationException("the video cannot be decoded");
            }

            readFormat(decoder);
            play(decoder);
        }
        catch (Exception exception)
        {
            error ??= exception.Message;
        }
        finally
        {
            // Closes the file
            decoder?.Dispose();

            lock (frameLock)
            {
                foreach (Frame frame in ready.Concat(spares))
                {
                    frame.Free();
                }

                ready.Clear();
                spares.Clear();
            }

            firstFrame.Set();
        }
    }

    private void readFormat(GodotObject decoder)
    {
        double rate = decoder.Call("get_framerate").AsDouble();
        frameSeconds = 1 / (rate > 0 ? rate : 24);
        frameCount = times?.Length ?? decoder.Call("get_frame_count").AsInt32();

        // The last frame stays as long as the others do on average
        double lastSeconds = times?.Length > 1 ? (times[^1] - times[0]) / (times.Length - 1) : frameSeconds;
        Length = frameCount > 0 ? timeOf(frameCount - 1) + lastSeconds : double.PositiveInfinity;

        Vector2 size = decoder.Call("get_actual_resolution").AsVector2I();

        for (float pixels = size.X * size.Y; pixels > max_pixels; pixels /= 4)
        {
            halvings++;
        }

        double pixelShape = decoder.Call("get_sar").AsDouble();

        if (pixelShape > 0)
        {
            size.X *= (float)pixelShape;
        }

        // Counterclockwise degrees in a signed byte, where half a turn does not fit and comes out as 76
        int rotation = decoder.Call("get_rotation").AsInt32();
        turns = Math.Abs(rotation) == 76 ? 2 : Mathf.PosMod(-Mathf.RoundToInt(rotation / 90f), 4);
        Size = turns % 2 == 1 ? new(size.Y, size.X) : size;

        fullRange = decoder.Call("is_full_color_range").AsBool();
        string profile = decoder.Call("get_color_profile").AsString();
        bool unknown = string.IsNullOrEmpty(profile) || profile is "unknown" or "reserved";

        // How red, green and blue were mixed: for standard, very large and high definition. Files that do not say are
        // taken by their size, like video players do.
        colors =
            profile is "smpte170m" or "bt470bg" or "bt470m" or "smpte240m" || (unknown && size.Y < 720) ? new(1.402f, 0.344136f, 0.714136f, 1.772f)
            : profile == "bt2020" ? new(1.4746f, 0.16455f, 0.57135f, 1.8814f)
            : new(1.5748f, 0.1873f, 0.4681f, 1.8556f);
    }

    private double timeOf(int frame) => times != null ? times[Math.Clamp(frame, 0, times.Length - 1)] : frame * frameSeconds;

    /// <summary>
    /// The frame on screen at <paramref name="time"/> seconds
    /// </summary>
    private int frameAt(double time)
    {
        int frame;

        if (times != null)
        {
            int index = Array.BinarySearch(times, time);
            frame = index >= 0 ? index : ~index - 1;
        }
        else
        {
            // A little more, so a frame's own time never gives the one before it
            frame = (int)Math.Min(time / frameSeconds + 0.001, int.MaxValue);
        }

        return Math.Clamp(frame, 0, Math.Max(frameCount - 1, 0));
    }

    private void play(GodotObject decoder)
    {
        // Opening decoded the first frame
        int frame = 0;
        long round = 0;
        int leftOut = 0;
        bool endless = double.IsPositiveInfinity(Length);

        hand(decoder, timeOf(0), true);
        firstFrame.Set();

        while (!stopping)
        {
            double target;
            double oldest;
            bool full;

            lock (frameLock)
            {
                target = Math.Max(wanted, timeOf(0));
                oldest = oldestTime;
                full = ready.Count >= frames_ahead;
            }

            double start = repeats && !endless ? round * Length : 0;
            double behind = target - (start + timeOf(frame));

            // A tenth of a second of slack, as a jump can end up one frame later than asked
            if (!endless && (behind > jump_seconds || target < oldest - 0.1))
            {
                long targetRound = repeats ? (long)(target / Length) : 0;
                double targetStart = targetRound * Length;
                int targetFrame = frameAt(target - targetStart);

                if (targetRound != round || targetFrame != frame || target < oldest - 0.1)
                {
                    round = targetRound;
                    frame = jump(decoder, targetFrame);
                    leftOut = 0;
                    hand(decoder, targetStart + timeOf(frame), true);
                    continue;
                }
            }

            bool last = !endless && frame >= frameCount - 1;

            if (full || (last && (!repeats || frameCount == 1)))
            {
                wake.WaitOne(10);
                continue;
            }

            if (last)
            {
                round++;
                frame = jump(decoder, 0);
                hand(decoder, round * Length + timeOf(frame), false);
                continue;
            }

            frame++;

            // Left out when the one after it is due already
            bool late = start + timeOf(frame + 1) <= target && leftOut < max_left_out && (endless || frame < frameCount - 1);
            decoder.Call(next_frame, late);

            if (late)
            {
                leftOut++;
                continue;
            }

            leftOut = 0;
            hand(decoder, start + timeOf(frame), false);
        }
    }

    /// <summary>
    /// Decodes <paramref name="target"/> next and returns the frame that really came. The decoder looks frames up by
    /// time, as if all were shown equally long.
    /// </summary>
    private int jump(GodotObject decoder, int target)
    {
        if (times == null)
        {
            decoder.Call(seek_frame, target);
            return target;
        }

        // It compares whole milliseconds
        int asked = Math.Max(0, (int)(times[target] / frameSeconds + 0.001));
        double milliseconds = Math.Floor(asked * frameSeconds * 1000 + 0.0001);
        int frame = Array.FindIndex(times, time => Math.Floor(time * 1000 + 0.0001) >= milliseconds);

        if (frame < 0 || frame > target)
        {
            frame = target;
        }

        decoder.Call(seek_frame, asked);

        while (frame < target && !stopping)
        {
            frame++;
            decoder.Call(next_frame, frame < target);
        }

        return frame;
    }

    /// <summary>
    /// Queues the decoder's current picture for the main thread. After a jump the frames from before it are dropped.
    /// </summary>
    private void hand(GodotObject decoder, double time, bool jumped)
    {
        Frame frame;

        lock (frameLock)
        {
            if (jumped)
            {
                while (ready.TryDequeue(out Frame old))
                {
                    spares.Push(old);
                }
            }

            frame = spares.Count > 0 ? spares.Pop() : new Frame();
        }

        copy(decoder, get_y, frame.Y);
        copy(decoder, get_u, frame.U);
        copy(decoder, get_v, frame.V);
        frame.Time = time;
        frame.Jumped = jumped;

        lock (frameLock)
        {
            if (jumped)
            {
                oldestTime = time;
            }

            ready.Enqueue(frame);
        }
    }

    private void copy(GodotObject decoder, StringName plane, Image target)
    {
        // The decoder writes every frame into the same pictures
        using var source = (Image)decoder.Call(plane).AsGodotObject();
        target.CopyFrom(source);

        for (int i = 0; i < halvings; i++)
        {
            target.ShrinkX2();
        }
    }
}
