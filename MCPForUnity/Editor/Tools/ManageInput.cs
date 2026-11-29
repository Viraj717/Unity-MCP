using System;
using System.Collections.Generic;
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
        public static object HandleCommand(JObject p)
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
                if (action == "drag")
                {
                    if (!TryPoint(p["end_position"], p["end_target"]?.ToString(), out to))
                        return new ErrorResponse("drag requires end_position=[x,y] or end_target.");
                    if (!Dispatch(from, PointerEventData.InputButton.Left, true, out var dragTarget))
                        return new ErrorResponse("No UI or physics target was hit at the drag start.");
                    DispatchDragEnd(to, dragTarget);
                    return new SuccessResponse("Drag dispatched.", new { action, start = new[] { from.x, from.y }, end = new[] { to.x, to.y } });
                }

                int count = action == "double_click" ? 2 : 1;
                bool hitAny = false;
                for (int i = 0; i < count; i++) hitAny |= Dispatch(from, PointerEventData.InputButton.Left, false, out _);
                if (!hitAny) return new ErrorResponse("No UI or 2D/3D physics target was hit at that point.");
                return new SuccessResponse("Pointer action dispatched through Unity EventSystem/physics.", new { action, position = new[] { from.x, from.y }, playMode = true, simulator = p["coordinate_space"]?.ToString() == "device_simulator" });
            }
            catch (Exception ex) { return new ErrorResponse("Input dispatch failed: " + ex.Message); }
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
            if (rect != null) { point = RectTransformUtility.WorldToScreenPoint(null, rect.position); return true; }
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

        private static bool Dispatch(Vector2 position, PointerEventData.InputButton button, bool beginDrag, out GameObject dispatchedTarget)
        {
            dispatchedTarget = null;
            var es = EventSystem.current;
            var data = es != null ? new PointerEventData(es) { position = position, button = button } : null;
            var hits = new List<RaycastResult>();
            if (es != null) es.RaycastAll(data, hits);
            GameObject hit = hits.Count > 0 ? hits[0].gameObject : null;
            if (hit != null)
            {
                dispatchedTarget = hit;
                var click = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
                var down = ExecuteEvents.GetEventHandler<IPointerDownHandler>(hit);
                if (down == null) down = click;
                data.pointerPressRaycast = hits[0]; data.pointerCurrentRaycast = hits[0];
                data.pointerPress = down; data.rawPointerPress = hit;
                if (down != null) ExecuteEvents.Execute(down, data, ExecuteEvents.pointerDownHandler);
                if (beginDrag)
                {
                    var drag = ExecuteEvents.GetEventHandler<IDragHandler>(hit);
                    if (drag != null) { ExecuteEvents.Execute(drag, data, ExecuteEvents.beginDragHandler); ExecuteEvents.Execute(drag, data, ExecuteEvents.dragHandler); }
                }
                else
                {
                    if (down != null) ExecuteEvents.Execute(down, data, ExecuteEvents.pointerUpHandler);
                    if (click != null && click == down) ExecuteEvents.Execute(click, data, ExecuteEvents.pointerClickHandler);
                }
                return true;
            }

            Camera cam = Camera.main;
            if (cam != null)
            {
                Ray ray = cam.ScreenPointToRay(position);
                if (UnityEngine.Physics.Raycast(ray, out var h))
                { dispatchedTarget = h.collider.gameObject; if (data != null) ExecuteEvents.Execute(dispatchedTarget, data, ExecuteEvents.pointerClickHandler); dispatchedTarget.SendMessage("OnMouseDown", SendMessageOptions.DontRequireReceiver); return true; }
                var h2 = UnityEngine.Physics2D.GetRayIntersection(ray);
                if (h2.collider != null) { dispatchedTarget = h2.collider.gameObject; if (data != null) ExecuteEvents.Execute(dispatchedTarget, data, ExecuteEvents.pointerClickHandler); dispatchedTarget.SendMessage("OnMouseDown", SendMessageOptions.DontRequireReceiver); return true; }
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
