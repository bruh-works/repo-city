#if UNITY_EDITOR
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// Editor only, compiled out of every build (the trailer's footage, Nov 25): each frame of the Game view as the player
    /// sees it, HUD and all, read at the end of the frame and piped to ffmpeg as near-lossless H.264 (one MP4 a shot). With
    /// Time.captureFramerate at 60 the game's clock moves a sixtieth of a second a frame however long a frame takes to
    /// write, so the footage plays at the game's own speed. The trailer's steps are in Editor/RepoCityTrailer.cs.
    /// </summary>
    public sealed class FrameTap : MonoBehaviour
    {
        public static FrameTap Instance { get; private set; }
        /// <summary>The ffmpeg to run (a full path, or "ffmpeg" on the PATH).</summary>
        public string Ffmpeg = "ffmpeg";
        /// <summary>Frames written to the shot being recorded.</summary>
        public int Frames { get; private set; }
        public bool Recording => path != null;
        /// <summary>What went wrong with the last shot's file ("" nothing).</summary>
        public string Error { get; private set; } = "";
        /// <summary>Each frame before it renders (LateUpdate): the shot's own business, like keeping the HUD hidden.</summary>
        public Action BeforeRender;
        /// <summary>Each frame once it's written, with its number in the shot (from 0).</summary>
        public Action<int> AfterFrame;
        /// <summary>The frames exactly as the screen shows them (the opening film's last shot, which must match play).
        /// Off, they keep the lifted look the trailer's footage was recorded with.</summary>
        public bool AsShown;

        string path, lastError = "";
        int width, height;
        Process ffmpeg;
        Stream input;
        RenderTexture rt;
        Texture2D readback;
        byte[] buffer;

        public static FrameTap Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("Frame tap");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<FrameTap>();
            return Instance;
        }

        /// <summary>Starts a shot: every frame from the next one goes to <paramref name="file"/> at this size.</summary>
        public void Begin(string file, int w, int h)
        {
            End();
            path = file;
            width = w;
            height = h;
            Frames = 0;
            Error = lastError = "";
        }

        /// <summary>Ends the shot: ffmpeg finishes its file.</summary>
        public void End()
        {
            path = null;
            if (input != null)
            {
                try { input.Flush(); input.Close(); } catch (Exception e) { Error = e.Message; }
                input = null;
            }
            if (ffmpeg != null)
            {
                if (!ffmpeg.WaitForExit(300000)) Error = "ffmpeg didn't finish the file";
                else if (ffmpeg.ExitCode != 0) Error = $"ffmpeg exited {ffmpeg.ExitCode}: {lastError}";
                ffmpeg.Dispose();
                ffmpeg = null;
            }
        }

        void LateUpdate() => BeforeRender?.Invoke();

        IEnumerator Start()
        {
            var end = new WaitForEndOfFrame();
            while (true)
            {
                yield return end;
                if (path != null) Grab();
            }
        }

        void Grab()
        {
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            if (rt == null || rt.width != width || rt.height != height || rt.sRGB == AsShown)
            {
                if (rt != null) rt.Release();
                // The screenshot's bytes are already the screen's (sRGB). Copied into an sRGB target they're encoded a
                // second time: blacks lift to slate and the greens go pastel (the Nov 25 trailer footage has that look).
                // AsShown copies them as they are, so the file is the picture the player sees.
                rt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, AsShown ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
                readback = new Texture2D(width, height, TextureFormat.RGBA32, false);
                buffer = new byte[width * height * 4];
            }
            Graphics.Blit(shot, rt); // (the Game view is set to the shot's size; this only makes sure)
            Destroy(shot);
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            readback.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            RenderTexture.active = was;
            readback.GetRawTextureData<byte>().CopyTo(buffer);
            if (ffmpeg == null && !Open()) { path = null; return; }
            try { input.Write(buffer, 0, buffer.Length); }
            catch (Exception e) { Error = $"writing a frame: {e.Message} {lastError}"; path = null; return; }
            AfterFrame?.Invoke(Frames);
            Frames++;
        }

        // ffmpeg reads raw frames (bottom row first, so flipped) and writes H.264 at CRF 12, 4:2:0, 60 a second.
        bool Open()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var info = new ProcessStartInfo(Ffmpeg,
                $"-y -loglevel error -f rawvideo -pix_fmt rgba -s {width}x{height} -r 60 -i - -vf vflip " +
                $"-c:v libx264 -preset fast -crf 12 -pix_fmt yuv420p -movflags +faststart \"{path}\"")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            try
            {
                ffmpeg = Process.Start(info);
                ffmpeg.ErrorDataReceived += (_, e) => { if (!string.IsNullOrEmpty(e.Data)) lastError = e.Data; };
                ffmpeg.BeginErrorReadLine();
                input = ffmpeg.StandardInput.BaseStream;
                return true;
            }
            catch (Exception e)
            {
                Error = $"ffmpeg didn't start ({Ffmpeg}): {e.Message}";
                ffmpeg = null;
                return false;
            }
        }

        void OnDestroy()
        {
            End();
            if (rt != null) rt.Release();
        }
    }
}
#endif
