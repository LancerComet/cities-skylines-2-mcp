using System;
using System.Collections;
using UnityEngine;

namespace CS2MCP
{
    /// <summary>
    /// MonoBehaviour helper that captures the screen at WaitForEndOfFrame —
    /// the only point in the frame where Unity reliably allows reading the
    /// back buffer (calling ScreenCapture from a system update returns null).
    /// Completes the BridgeRequest itself, so the handler returns no response.
    /// </summary>
    public sealed class ScreenshotRunner : MonoBehaviour
    {
        private static ScreenshotRunner s_Instance;

        public static ScreenshotRunner Ensure()
        {
            if (s_Instance == null)
            {
                var host = new GameObject("CS2MCP.ScreenshotRunner")
                {
                    hideFlags = HideFlags.HideAndDontSave,
                };
                DontDestroyOnLoad(host);
                s_Instance = host.AddComponent<ScreenshotRunner>();
            }
            return s_Instance;
        }

        public void Capture(BridgeRequest request)
        {
            StartCoroutine(CaptureRoutine(request));
        }

        private IEnumerator CaptureRoutine(BridgeRequest request)
        {
            yield return new WaitForEndOfFrame();

            Texture2D captured = null;
            Texture2D output = null;
            try
            {
                captured = ScreenCapture.CaptureScreenshotAsTexture();
                if (captured == null)
                {
                    // Fallback: read the back buffer directly.
                    captured = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                    captured.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
                    captured.Apply();
                }

                output = captured;
                if (request.TryGetInt("width", out int width) && width > 0 && width < captured.width)
                {
                    output = Downscale(captured, width);
                }

                byte[] png = ImageConversion.EncodeToPNG(output);
                if (png == null || png.Length == 0)
                {
                    request.Complete(BridgeResponse.Error(500, "PNG encode failed"));
                }
                else
                {
                    request.Complete(BridgeResponse.Png(png));
                }
            }
            catch (Exception e)
            {
                request.Complete(BridgeResponse.Error(500, $"screenshot failed: {e.GetType().Name}: {e.Message}"));
            }
            finally
            {
                if (output != null && !ReferenceEquals(output, captured))
                {
                    Destroy(output);
                }
                if (captured != null)
                {
                    Destroy(captured);
                }
            }
        }

        /// <summary>
        /// UI-less capture: renders Camera.main into a render target (the same path the
        /// save-game preview uses), so the game UI is not in the image. When an info view
        /// is given, it is switched on for the capture and the previous one is restored.
        /// </summary>
        public void CaptureClean(BridgeRequest request, Game.Tools.ToolSystem tools, Game.Prefabs.InfoviewPrefab view)
        {
            StartCoroutine(CleanRoutine(request, tools, view));
        }

        private IEnumerator CleanRoutine(BridgeRequest request, Game.Tools.ToolSystem tools, Game.Prefabs.InfoviewPrefab view)
        {
            Game.Prefabs.InfoviewPrefab previous = tools != null ? tools.infoview : null;
            bool changed = tools != null && !ReferenceEquals(previous, view);
            if (changed)
            {
                tools.infoview = view;
                // Give the info view a few frames to apply its colors.
                for (int i = 0; i < 10; i++)
                {
                    yield return null;
                }
            }
            yield return new WaitForEndOfFrame();

            int width = 1280;
            if (request.TryGetInt("width", out int w) && w >= 64 && w <= 3840)
            {
                width = w;
            }
            int height = Mathf.Max(1, Mathf.RoundToInt((float)Screen.height * width / Mathf.Max(1, Screen.width)));

            RenderTexture rt = null;
            Texture2D tex = null;
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                Camera cam = Camera.main;
                if (cam == null)
                {
                    request.Complete(BridgeResponse.Error(503, "no main camera"));
                    yield break;
                }
                rt = Game.UI.ScreenCaptureHelper.CreateRenderTarget("CS2MCP-Clean", width, height);
                Game.UI.ScreenCaptureHelper.CaptureScreenshot(cam, rt, new Game.UI.Menu.MenuHelpers.SaveGamePreviewSettings());
                RenderTexture.active = rt;
                tex = new Texture2D(width, height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                RenderTexture.active = previousActive;

                byte[] png = ImageConversion.EncodeToPNG(tex);
                request.Complete(png == null || png.Length == 0
                    ? BridgeResponse.Error(500, "PNG encode failed")
                    : BridgeResponse.Png(png));
            }
            catch (Exception e)
            {
                request.Complete(BridgeResponse.Error(500, $"clean screenshot failed: {e.GetType().Name}: {e.Message}"));
            }
            finally
            {
                RenderTexture.active = previousActive;
                if (tex != null)
                {
                    Destroy(tex);
                }
                if (rt != null)
                {
                    rt.Release();
                    Destroy(rt);
                }
                if (changed)
                {
                    tools.infoview = previous;
                }
            }
        }

        private static Texture2D Downscale(Texture2D source, int targetWidth)
        {
            int targetHeight = Mathf.Max(1, Mathf.RoundToInt((float)source.height * targetWidth / source.width));
            RenderTexture rt = RenderTexture.GetTemporary(targetWidth, targetHeight, 0);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                var result = new Texture2D(targetWidth, targetHeight, TextureFormat.RGB24, false);
                result.ReadPixels(new Rect(0, 0, targetWidth, targetHeight), 0, 0);
                result.Apply();
                return result;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
