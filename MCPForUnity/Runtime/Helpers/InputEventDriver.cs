using System;
using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;

namespace MCPForUnity.Runtime.Helpers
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
            if (driver == null)
            {
                UnityEngine.Object.Destroy(go);
                tcs.TrySetResult((false, "Unity could not create the runtime input driver.", "unavailable"));
                return tcs.Task;
            }
            driver.StartCoroutine(driver.Run(position, Mathf.Clamp(clicks, 1, 2), tcs));
            return tcs.Task;
        }

        private IEnumerator Run(Vector2 position, int clicks, TaskCompletionSource<(bool, string, string)> tcs)
        {
            const string backend = "Input System Mouse";
            string error = ResolveMouse(out object inputSystem, out object pos, out object button);
            if (error != null)
            {
                tcs.TrySetResult((false, error, "unavailable"));
                Destroy(gameObject);
                yield break;
            }

            error = QueueDelta(inputSystem, pos, position, typeof(Vector2));
            if (error == null) error = QueueDelta(inputSystem, button, 0f, typeof(float));
            if (error != null) { tcs.TrySetResult((false, error, backend)); Destroy(gameObject); yield break; }
            yield return null;
            for (int i = 0; i < clicks; i++)
            {
                error = QueueDelta(inputSystem, pos, position, typeof(Vector2));
                if (error == null) error = QueueDelta(inputSystem, button, 1f, typeof(float));
                if (error != null) { tcs.TrySetResult((false, error, backend)); Destroy(gameObject); yield break; }
                yield return null;
                error = QueueDelta(inputSystem, button, 0f, typeof(float));
                if (error != null) { tcs.TrySetResult((false, error, backend)); Destroy(gameObject); yield break; }
                yield return null;
            }
            tcs.TrySetResult((true, "Input events processed.", backend));
            Destroy(gameObject);
        }

        private static string ResolveMouse(out object inputSystem, out object position, out object button)
        {
            inputSystem = position = button = null;
            try
            {
                var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                Type Find(string name) { foreach (var assembly in assemblies) { var type = assembly.GetType(name, false); if (type != null) return type; } return null; }
                Type inputSystemType = Find("UnityEngine.InputSystem.InputSystem");
                Type mouseType = Find("UnityEngine.InputSystem.Mouse");
                if (inputSystemType == null || mouseType == null) return "This project has no Input System package for gameplay input injection.";
                object mouse = mouseType.GetProperty("current", StaticPublic)?.GetValue(null);
                if (mouse == null) return "Input System has no active Mouse device to receive the click.";
                inputSystem = inputSystemType;
                position = mouseType.GetProperty("position")?.GetValue(mouse);
                button = mouseType.GetProperty("leftButton")?.GetValue(mouse);
                return position == null || button == null ? "Could not resolve Input System Mouse controls." : null;
            }
            catch (Exception ex) { return "Could not initialize Input System mouse: " + ex.GetBaseException().Message; }
        }

        private static string QueueDelta(object inputSystemObject, object control, object value, Type valueType)
        {
            try
            {
                var inputSystem = (Type)inputSystemObject;
                MethodInfo method = null;
                foreach (var candidate in inputSystem.GetMethods(StaticPublic))
                {
                    if (candidate.Name != "QueueDeltaStateEvent" || !candidate.IsGenericMethodDefinition || candidate.GetParameters().Length != 3) continue;
                    method = candidate;
                    break;
                }
                if (method == null) return "InputSystem.QueueDeltaStateEvent was not found.";
                method.MakeGenericMethod(valueType).Invoke(null, new[] { control, value, (object)-1d });
                return null;
            }
            catch (Exception ex) { return "Could not queue Input System event: " + ex.GetBaseException().Message; }
        }
    }
}
