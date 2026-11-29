using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;

namespace MCPForUnity.Editor.Tools
{
    /// <summary>Queues actual Input System mouse events so gameplay Update methods receive them.</summary>
    public sealed class InputEventDriver : MonoBehaviour
    {
        private static readonly BindingFlags StaticPublic = BindingFlags.Public | BindingFlags.Static;

        public static Task<(bool success, string message, string backend)> SendMouseAsync(Vector2 position, int clicks)
        {
            var tcs = new TaskCompletionSource<(bool, string, string)>();
            var go = new GameObject("MCP Input Event Driver") { hideFlags = HideFlags.HideAndDontSave };
            var driver = go.AddComponent<InputEventDriver>();
            driver.StartCoroutine(driver.Run(position, Mathf.Clamp(clicks, 1, 2), tcs));
            return tcs.Task;
        }

        private IEnumerator Run(Vector2 position, int clicks, TaskCompletionSource<(bool, string, string)> tcs)
        {
            string backend = "Input System Mouse";
            try
            {
                var asm = AppDomain.CurrentDomain.GetAssemblies();
                Type Find(string name) { foreach (var a in asm) { var t = a.GetType(name, false); if (t != null) return t; } return null; }
                Type inputSystem = Find("UnityEngine.InputSystem.InputSystem");
                Type mouseType = Find("UnityEngine.InputSystem.Mouse");
                if (inputSystem == null || mouseType == null)
                {
                    tcs.TrySetResult((false, "This project has no Input System package. Direct EventSystem fallback is not used for gameplay clicks because it cannot trigger scripts polling device input.", "unavailable"));
                    Destroy(gameObject);
                    yield break;
                }

                object mouse = mouseType.GetProperty("current", StaticPublic)?.GetValue(null);
                if (mouse == null)
                {
                    tcs.TrySetResult((false, "Input System has no active Mouse device to receive the click.", "unavailable"));
                    Destroy(gameObject);
                    yield break;
                }
                object pos = mouseType.GetProperty("position")?.GetValue(mouse);
                object button = mouseType.GetProperty("leftButton")?.GetValue(mouse);
                if (pos == null || button == null) throw new InvalidOperationException("Could not resolve Mouse position/button controls.");

                QueueDelta(inputSystem, pos, position, typeof(Vector2));
                QueueDelta(inputSystem, button, 0f, typeof(float));
                yield return null;
                for (int i = 0; i < clicks; i++)
                {
                    QueueDelta(inputSystem, pos, position, typeof(Vector2));
                    QueueDelta(inputSystem, button, 1f, typeof(float));
                    yield return null;
                    QueueDelta(inputSystem, button, 0f, typeof(float));
                    yield return null;
                }
                tcs.TrySetResult((true, "Input events processed.", backend));
            }
            catch (Exception ex) { tcs.TrySetResult((false, "Input System injection failed: " + ex.GetBaseException().Message, backend)); }
            Destroy(gameObject);
        }

        private static void QueueDelta(Type inputSystem, object control, object value, Type valueType)
        {
            MethodInfo method = null;
            foreach (var candidate in inputSystem.GetMethods(StaticPublic))
            {
                if (candidate.Name != "QueueDeltaStateEvent" || !candidate.IsGenericMethodDefinition || candidate.GetParameters().Length != 3) continue;
                method = candidate;
                break;
            }
            if (method == null) throw new MissingMethodException("InputSystem.QueueDeltaStateEvent was not found.");
            method.MakeGenericMethod(valueType).Invoke(null, new[] { control, value, (object)-1d });
        }
    }
}
