using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MCPForUnity.Editor.Helpers;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MCPForUnity.Editor.Tools
{
    /// <summary>Dispatches fast pointer actions to Unity's live EventSystem and physics.</summary>
    [McpForUnityTool("manage_input")]
    public static class ManageInput
    {
        public static async Task<object> HandleCommand(JObject p)
        {
            if (p == null) return new ErrorResponse("Parameters cannot be null.");
            string action = p["action"]?.ToString()?.ToLowerInvariant();
            if (action == "ping") return new SuccessResponse("Unity input dispatcher ready.");
            if (action != "click" && action != "double_click" && action != "tap" && action != "drag")
                return new ErrorResponse("action must be ping, click, double_click, tap, or drag.");
            if (!EditorApplication.isPlaying)
                return new ErrorResponse("Pointer actions require Play mode so they reach the live game.");

            try
            {
                Vector2 from, to;
                string target = p["target"]?.ToString();
                if (!TryPoint(p["position"], target, out from))
                    return new ErrorResponse("Provide position=[x,y] in Game/Device Simulator pixels, or a target GameObject name/path with a visible RectTransform or Collider.");
                // Image/screenshot coordinates use a top-left origin; Unity screen points use bottom-left.
                if (p["position"] is JArray) from.y = Screen.height - from.y;
                if (!IsOnScreen(from))
                    return new ErrorResponse("The resolved pointer position is outside the active Game/Device Simulator view. Use visible simulator pixels or choose an on-screen target.");
                if (action == "drag")
                {
                    if (!TryPoint(p["end_position"], p["end_target"]?.ToString(), out to))
                        return new ErrorResponse("drag requires end_position=[x,y] or end_target.");
                    if (p["end_position"] is JArray) to.y = Screen.height - to.y;
                    if (!IsOnScreen(to)) return new ErrorResponse("The resolved drag end position is outside the active Game/Device Simulator view.");
                    if (!Dispatch(from, PointerEventData.InputButton.Left, true, true, out var dragTarget, out var dragHandler))
                        return new ErrorResponse("No UI or physics target was hit at the drag start.");
                    DispatchDragEnd(to, dragTarget);
                    return new SuccessResponse("Drag dispatched.", new { action, target = dragTarget.name, handler = dragHandler, start = new[] { from.x, from.y }, end = new[] { to.x, to.y } });
                }

                // Hit-test only for reporting. The queued Input System event is the
                // single source of input; also invoking EventSystem handlers here would
                // double-trigger buttons and gameplay actions.
                Dispatch(from, PointerEventData.InputButton.Left, false, false, out var dispatched, out var dispatchedHandler);
                int count = action == "double_click" ? 2 : 1;
                var injected = await InputEventScheduler.SendMouseAsync(from, count);
                if (!injected.success) return new ErrorResponse(injected.message);
                return new SuccessResponse("Input System mouse event processed by the running game.", new { action, target = dispatched != null ? dispatched.name : null, handler = dispatchedHandler, position = new[] { from.x, from.y }, playMode = true, simulator = (p["coordinate_space"] ?? p["coordinateSpace"])?.ToString() == "device_simulator", inputBackend = injected.backend });
            }
            catch (Exception ex) { return new ErrorResponse("Input dispatch failed: " + ex); }
        }

        private static bool TryPoint(JToken raw, string target, out Vector2 point)
        {
            point = Vector2.zero;
            if (raw is JArray a && a.Count >= 2)
            { point = new Vector2(a[0].Value<float>(), a[1].Value<float>()); return true; }
            if (string.IsNullOrWhiteSpace(target)) return false;
            GameObject go = GameObject.Find(target);
            if (go == null)
            {
                foreach (var candidate in UnityEngine.Resources.FindObjectsOfTypeAll<GameObject>())
                    if (candidate.scene.IsValid() && (candidate.name == target || GetPath(candidate.transform) == target)) { go = candidate; break; }
            }
            if (go == null) return false;
            var rect = go.GetComponent<RectTransform>();
            if (rect != null)
            {
                var canvas = rect.GetComponentInParent<Canvas>();
                point = RectTransformUtility.WorldToScreenPoint(canvas != null ? canvas.worldCamera : null, rect.position);
                return true;
            }
            var renderer = go.GetComponent<Renderer>();
            var collider = go.GetComponent<Collider>();
            var collider2D = go.GetComponent<Collider2D>();
            Vector3 world = renderer != null ? renderer.bounds.center : collider != null ? collider.bounds.center : collider2D != null ? (Vector3)collider2D.bounds.center : go.transform.position;
            Camera cam = Camera.main;
            if (cam == null) return false;
            Vector3 screen = cam.WorldToScreenPoint(world);
            if (screen.z <= 0) return false;
            point = screen; return true;
        }

        private static string GetPath(Transform t) { string s=t.name; while(t.parent!=null){t=t.parent;s=t.name+"/"+s;} return s; }

        private static bool IsOnScreen(Vector2 position) => position.x >= 0 && position.y >= 0 && position.x <= Screen.width && position.y <= Screen.height;

        private static bool Dispatch(Vector2 position, PointerEventData.InputButton button, bool beginDrag, bool invokeEvents, out GameObject dispatchedTarget, out string handlerName)
        {
            dispatchedTarget = null;
            handlerName = null;
            var es = EventSystem.current;
            var data = es != null ? new PointerEventData(es) { position = position, button = button } : null;
            var hits = new List<RaycastResult>();
            if (es != null) es.RaycastAll(data, hits);
            // Ignore full-screen graphics/backgrounds that block raycasts but have no handler.
            // Choose the first hit that can actually consume the requested pointer action.
            foreach (var hitInfo in hits)
            {
                var hit = hitInfo.gameObject;
                var click = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
                var down = ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit);
                var drag = ExecuteEvents.GetEventHandler<IDragHandler>(hit);
                if (beginDrag ? drag == null : click == null && down == null) continue;
                dispatchedTarget = beginDrag ? drag : click ?? down;
                handlerName = beginDrag ? typeof(IDragHandler).Name : click != null ? typeof(IPointerClickHandler).Name : typeof(IPointerDownHandler).Name;
                data.pointerPressRaycast = hitInfo; data.pointerCurrentRaycast = hitInfo;
                data.pointerPress = down; data.rawPointerPress = hit;
                if (invokeEvents && down != null) ExecuteEvents.Execute(down, data, ExecuteEvents.pointerDownHandler);
                if (beginDrag)
                {
                    data.pointerDrag = drag;
                    if (invokeEvents)
                    {
                        ExecuteEvents.Execute(drag, data, ExecuteEvents.beginDragHandler);
                        ExecuteEvents.Execute(drag, data, ExecuteEvents.dragHandler);
                    }
                }
                else if (invokeEvents)
                {
                    if (down != null) ExecuteEvents.Execute(down, data, ExecuteEvents.pointerUpHandler);
                    if (click != null && (down == null || click == down)) ExecuteEvents.Execute(click, data, ExecuteEvents.pointerClickHandler);
                }
                return true;
            }

            Camera cam = Camera.main;
            if (cam != null)
            {
                Ray ray = cam.ScreenPointToRay(position);
                if (UnityEngine.Physics.Raycast(ray, out var h))
                {
                    dispatchedTarget = ExecuteEvents.GetEventHandler<IPointerClickHandler>(h.collider.gameObject) ?? h.collider.gameObject;
                    handlerName = "Physics.Raycast";
                    if (invokeEvents)
                    {
                        if (data != null) ExecuteEvents.Execute(dispatchedTarget, data, ExecuteEvents.pointerClickHandler);
                        dispatchedTarget.SendMessage("OnMouseDown", SendMessageOptions.DontRequireReceiver);
                        dispatchedTarget.SendMessage("OnMouseUp", SendMessageOptions.DontRequireReceiver);
                    }
                    return true;
                }
                var h2 = UnityEngine.Physics2D.GetRayIntersection(ray);
                if (h2.collider != null)
                {
                    dispatchedTarget = ExecuteEvents.GetEventHandler<IPointerClickHandler>(h2.collider.gameObject) ?? h2.collider.gameObject;
                    handlerName = "Physics2D.GetRayIntersection";
                    if (invokeEvents)
                    {
                        if (data != null) ExecuteEvents.Execute(dispatchedTarget, data, ExecuteEvents.pointerClickHandler);
                        dispatchedTarget.SendMessage("OnMouseDown", SendMessageOptions.DontRequireReceiver);
                        dispatchedTarget.SendMessage("OnMouseUp", SendMessageOptions.DontRequireReceiver);
                    }
                    return true;
                }
            }
            return false;
        }

        private static void DispatchDragEnd(Vector2 position, GameObject target)
        {
            var es = EventSystem.current;
            if (es == null || target == null) return;
            var data = new PointerEventData(es) { position = position, button = PointerEventData.InputButton.Left, pointerDrag = ExecuteEvents.GetEventHandler<IDragHandler>(target) };
            if (data.pointerDrag != null) { ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.dragHandler); ExecuteEvents.Execute(data.pointerDrag, data, ExecuteEvents.endDragHandler); }
            var up = ExecuteEvents.GetEventHandler<IPointerUpHandler>(target);
            if (up != null) ExecuteEvents.Execute(up, data, ExecuteEvents.pointerUpHandler);
        }
    }
}
