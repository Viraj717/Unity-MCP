using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace MCPForUnity.Editor.Helpers
{
    /// <summary>
    /// Queues real Input System mouse states from the Editor update pump so MCP input
    /// does not wait on a temporary runtime GameObject coroutine.
    /// </summary>
    internal static class InputEventScheduler
    {
        private static readonly BindingFlags StaticPublic = BindingFlags.Public | BindingFlags.Static;
        private static readonly BindingFlags InstancePublic = BindingFlags.Public | BindingFlags.Instance;
        private static readonly Queue<Request> Pending = new Queue<Request>();
        private static Request active;
        private static bool updateHooked;

        private sealed class Request
        {
            public object InputSystem;
            public object Mouse;
            public Type StateType;
            public object LeftButton;
            public Vector2 Position;
            public int Clicks;
            public int Step;
            public TaskCompletionSource<(bool success, string message, string backend)> Completion;
        }

        public static Task<(bool success, string message, string backend)> SendMouseAsync(Vector2 position, int clicks)
        {
            var completion = new TaskCompletionSource<(bool, string, string)>();
            string error = ResolveMouse(out object inputSystem, out object mouse, out Type stateType, out object leftButton);
            if (error != null)
            {
                completion.TrySetResult((false, error, "unavailable"));
                return completion.Task;
            }

            Pending.Enqueue(new Request
            {
                InputSystem = inputSystem,
                Mouse = mouse,
                StateType = stateType,
                LeftButton = leftButton,
                Position = position,
                Clicks = Mathf.Clamp(clicks, 1, 2),
                Completion = completion
            });
            if (!updateHooked)
            {
                updateHooked = true;
                EditorApplication.update += Tick;
            }
            EditorApplication.QueuePlayerLoopUpdate();
            return completion.Task;
        }

        private static void Tick()
        {
            if (active == null && Pending.Count > 0) active = Pending.Dequeue();
            if (active == null)
            {
                EditorApplication.update -= Tick;
                updateHooked = false;
                return;
            }

            if (!EditorApplication.isPlaying)
            {
                active.Completion.TrySetResult((false, "Play mode ended before the input event was processed.", "Input System Mouse"));
                active = null;
                return;
            }

            int finalStep = active.Clicks * 2;
            if (active.Step > finalStep)
            {
                active.Completion.TrySetResult((true, "Input System mouse events processed.", "Input System Mouse"));
                active = null;
                return;
            }

            // Prime a released state, then give each press and release its own Editor
            // update so gameplay can observe WasPressedThisFrame.
            bool pressed = active.Step > 0 && active.Step % 2 == 1;
            string error = QueueMouseState(active, pressed);
            if (error != null)
            {
                active.Completion.TrySetResult((false, error, "Input System Mouse"));
                active = null;
                return;
            }
            active.Step++;
            EditorApplication.QueuePlayerLoopUpdate();
        }

        private static string ResolveMouse(out object inputSystem, out object mouse, out Type stateType, out object leftButton)
        {
            inputSystem = mouse = leftButton = null;
            stateType = null;
            try
            {
                var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                Type Find(string name)
                {
                    foreach (var assembly in assemblies)
                    {
                        var type = assembly.GetType(name, false);
                        if (type != null) return type;
                    }
                    return null;
                }

                Type inputSystemType = Find("UnityEngine.InputSystem.InputSystem");
                Type mouseType = Find("UnityEngine.InputSystem.Mouse");
                stateType = Find("UnityEngine.InputSystem.LowLevel.MouseState");
                Type mouseButtonType = Find("UnityEngine.InputSystem.LowLevel.MouseButton");
                if (inputSystemType == null || mouseType == null || stateType == null || mouseButtonType == null)
                    return "This project has no compatible Input System mouse state for gameplay input injection.";

                mouse = mouseType.GetProperty("current", StaticPublic)?.GetValue(null);
                if (mouse == null) return "Input System has no active Mouse device to receive the click.";
                inputSystem = inputSystemType;
                leftButton = Enum.Parse(mouseButtonType, "Left");
                return null;
            }
            catch (Exception ex) { return "Could not initialize Input System mouse: " + ex.GetBaseException().Message; }
        }

        private static string QueueMouseState(Request request, bool pressed)
        {
            try
            {
                MethodInfo method = null;
                foreach (var candidate in ((Type)request.InputSystem).GetMethods(StaticPublic))
                {
                    if (candidate.Name != "QueueStateEvent" || !candidate.IsGenericMethodDefinition || candidate.GetParameters().Length != 3) continue;
                    method = candidate;
                    break;
                }
                if (method == null) return "InputSystem.QueueStateEvent was not found.";

                object state = Activator.CreateInstance(request.StateType);
                request.StateType.GetField("position", InstancePublic)?.SetValue(state, request.Position);
                MethodInfo withButton = request.StateType.GetMethod("WithButton", InstancePublic);
                if (withButton == null) return "Input System MouseState.WithButton was not found.";
                state = withButton.Invoke(state, new[] { request.LeftButton, (object)pressed });
                method.MakeGenericMethod(request.StateType).Invoke(null, new[] { request.Mouse, state, (object)-1d });
                return null;
            }
            catch (Exception ex) { return "Could not queue Input System event: " + ex.GetBaseException().Message; }
        }
    }
}
