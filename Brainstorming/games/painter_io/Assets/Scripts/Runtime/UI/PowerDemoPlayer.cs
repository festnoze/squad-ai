using UnityEngine;
using UnityEngine.Video;

namespace PainterIO.Runtime
{
    /// <summary>Plays a single muted, looping instructional clip while its popup is open.</summary>
    public sealed class PowerDemoPlayer : MonoBehaviour
    {
        private UnityEngine.UI.RawImage image;
        private VideoPlayer player;
        private string currentId;
        private bool preparing;

        public static PowerDemoPlayer Attach(UnityEngine.UI.RawImage target)
        {
            var demo = target.gameObject.AddComponent<PowerDemoPlayer>();
            demo.image = target;
            demo.player = target.gameObject.AddComponent<VideoPlayer>();
            demo.player.playOnAwake = false;
            demo.player.isLooping = true;
            demo.player.audioOutputMode = VideoAudioOutputMode.None;
            demo.player.renderMode = VideoRenderMode.APIOnly;
            demo.player.prepareCompleted += demo.OnPrepared;
            demo.player.errorReceived += demo.OnError;
            return demo;
        }

        public void Show(string id)
        {
            Stop();
            currentId = id;
            if (!Application.isPlaying) return;
            VideoClip clip = Resources.Load<VideoClip>("PowerDemos/" + id);
            if (clip == null)
            {
                Debug.LogWarning("[PowerDemo] Clip introuvable : " + id);
                return;
            }
            player.clip = clip;
            preparing = true;
            player.Prepare();
        }

        public void Stop()
        {
            currentId = null;
            if (player == null) return;
            if (Application.isPlaying && (preparing || player.isPrepared || player.isPlaying)) player.Stop();
            preparing = false;
            player.clip = null;
            if (image != null) image.texture = null;
        }

        private void OnPrepared(VideoPlayer source)
        {
            preparing = false;
            if (currentId == null || !isActiveAndEnabled || source.clip == null) return;
            image.texture = source.texture;
            source.Play();
        }

        private void OnError(VideoPlayer source, string message)
        {
            Debug.LogWarning("[PowerDemo] Impossible de lire " + currentId + ": " + message);
            Stop();
        }

        private void OnDisable() => Stop();

        private void OnDestroy()
        {
            if (player == null) return;
            player.prepareCompleted -= OnPrepared;
            player.errorReceived -= OnError;
            Stop();
        }
    }
}
