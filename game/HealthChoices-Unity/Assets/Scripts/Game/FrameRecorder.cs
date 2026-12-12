using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace HealthChoices.Game
{
    /// <summary>
    /// Records a gameplay video as numbered JPG frames: run with -autoplay -record [folder] [-fps 30].
    /// Game time is locked to the frame rate (Time.captureFramerate), so the result plays back smoothly even if
    /// saving frames is slow. markers.txt lists the frame number of every autoplay screenshot, for cutting.
    /// Stitch with ffmpeg: ffmpeg -framerate 30 -i frame_%05d.jpg -c:v libx264 -pix_fmt yuv420p out.mp4
    /// </summary>
    public class FrameRecorder : MonoBehaviour
    {
        public static FrameRecorder Active { get; private set; }
        public static bool Recording => Active != null;
        public int Frame { get; private set; }
        string dir;
        Texture2D tex;
        Task last = Task.CompletedTask;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            var i = Array.IndexOf(args, "-record");
            if (i < 0) return;
            var folder = i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : Path.Combine(Application.persistentDataPath, "video");
            var fi = Array.IndexOf(args, "-fps");
            var fps = fi >= 0 && fi + 1 < args.Length && int.TryParse(args[fi + 1], out var f) ? f : 30;
            var go = new GameObject("FrameRecorder");
            DontDestroyOnLoad(go);
            Active = go.AddComponent<FrameRecorder>();
            Active.dir = folder;
            Directory.CreateDirectory(folder);
            foreach (var old in Directory.GetFiles(folder, "frame_*.jpg")) File.Delete(old);
            File.WriteAllText(Path.Combine(folder, "markers.txt"), "");
            Time.captureFramerate = fps;
            Active.StartCoroutine(Active.Loop());
        }

        public static void Mark(string name)
        {
            if (Active == null) return;
            File.AppendAllText(Path.Combine(Active.dir, "markers.txt"), $"{Active.Frame} {name}\n");
        }

        IEnumerator Loop()
        {
            var eof = new WaitForEndOfFrame();
            while (true)
            {
                yield return eof;
                var w = Screen.width; var h = Screen.height;
                if (tex == null || tex.width != w || tex.height != h) tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
                var data = tex.GetRawTextureData<byte>().ToArray();
                var path = Path.Combine(dir, $"frame_{Frame:00000}.jpg");
                Frame++;
                // encode off the main thread, one frame at a time so memory stays flat
                last.Wait();
                last = Task.Run(() =>
                {
                    var jpg = ImageConversion.EncodeArrayToJPG(data, GraphicsFormat.R8G8B8_SRGB, (uint)w, (uint)h, 0, 88);
                    File.WriteAllBytes(path, jpg);
                });
            }
        }

        void OnApplicationQuit() { try { last.Wait(); } catch { } }
    }
}
