using UnityEngine;

namespace FogSimulation.Demo
{
    [DisallowMultipleComponent]
    public class FogDemoDoor : MonoBehaviour
    {
        public enum DoorMode
        {
            Swing,
            SlideUp,
            SlideSideways
        }

        public enum OpenMode
        {
            PressKey,
            PlayerNearby,
            Loop
        }

        #region Inspector
        [Header("Movement")]
        public DoorMode mode = DoorMode.Swing;
        [Range(-170f, 170f)] public float openAngle = 100f;
        [Tooltip("Optional. Leave it empty to turn from the edge of the door.")]
        public Transform pivot;
        public bool pivotOnOtherSide = false;
        [Tooltip("0 slides the full size of the door.")]
        public float slideDistance = 0f;
        [Range(0.1f, 5f)] public float duration = 0.8f;
        public AnimationCurve curve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Header("Opening")]
        public OpenMode openMode = OpenMode.PressKey;
        public KeyCode key = KeyCode.E;
        public float playerDistance = 3.5f;
        public float loopPause = 1.5f;
        #endregion

        #region State
        private Vector3 _closedPosition;
        private Quaternion _closedRotation;
        private Vector3 _hinge;
        private Vector3 _slide;
        private Vector3 _center;
        private float _progress;
        private float _wait;
        private bool _open;
        #endregion

        #region Lifecycle
        private void Reset()
        {
            FogCollider fog = GetComponent<FogCollider>();
            if (fog == null) fog = gameObject.AddComponent<FogCollider>();
            fog.type = FogColliderType.MovingWall;
        }

        private void Start()
        {
            _closedPosition = transform.position;
            _closedRotation = transform.rotation;
            Measure(out _hinge, out _slide, out _center);
        }

        private void Update()
        {
            UpdateRequest();
            float target = _open ? 1f : 0f;
            if (Mathf.Approximately(_progress, target)) return;
            _progress = Mathf.MoveTowards(_progress, target, Time.deltaTime / Mathf.Max(duration, 0.05f));
            Apply(curve.Evaluate(_progress));
        }
        #endregion

        #region Control
        public void Open() => _open = true;

        public void Close() => _open = false;

        public void Toggle() => _open = !_open;

        private void UpdateRequest()
        {
            if (openMode == OpenMode.Loop)
            {
                bool moving = _progress > 0f && _progress < 1f;
                _wait = moving ? 0f : _wait + Time.deltaTime;
                if (_wait < loopPause) return;
                _wait = 0f;
                Toggle();
                return;
            }

            bool near = IsPlayerNear();
            if (openMode == OpenMode.PlayerNearby) _open = near;
            else if (near && Input.GetKeyDown(key)) Toggle();
        }

        private bool IsPlayerNear()
        {
            Transform player = FogController.PlayerTransform;
            if (player == null) return false;
            Vector3 offset = player.position - _center;
            offset.y = 0f;
            return offset.sqrMagnitude <= playerDistance * playerDistance;
        }
        #endregion

        #region Movement
        private void Apply(float amount)
        {
            if (mode == DoorMode.Swing)
            {
                Quaternion turn = Quaternion.AngleAxis(openAngle * amount, Vector3.up);
                transform.SetPositionAndRotation(_hinge + turn * (_closedPosition - _hinge), turn * _closedRotation);
                return;
            }
            transform.position = _closedPosition + _slide * amount;
        }

        private void Measure(out Vector3 hinge, out Vector3 slide, out Vector3 center)
        {
            center = transform.position;
            Vector3 side = transform.right;
            float width = 1f;
            float height = 2f;

            FogCollider fog = GetComponent<FogCollider>();
            if (fog != null && fog.GetWallBox(out Vector3 boxCenter, out Vector2 axis, out Vector3 half))
            {
                center = boxCenter;
                side = new Vector3(axis.x, 0f, axis.y);
                width = half.x * 2f;
                height = half.y * 2f;
            }

            float sign = pivotOnOtherSide ? 1f : -1f;
            hinge = pivot != null ? pivot.position : center + side * (sign * width * 0.5f);
            bool up = mode == DoorMode.SlideUp;
            float distance = slideDistance > 0f ? slideDistance : (up ? height : width);
            slide = (up ? Vector3.up : side * sign) * distance;
        }
        #endregion

#if UNITY_EDITOR
        #region Editor
        private void OnDrawGizmosSelected()
        {
            if (Application.isPlaying) return;
            Measure(out Vector3 hinge, out Vector3 slide, out Vector3 center);
            Gizmos.color = Color.yellow;
            if (mode == DoorMode.Swing)
            {
                Gizmos.DrawLine(hinge + Vector3.down * 1.5f, hinge + Vector3.up * 1.5f);
                Vector3 arm = (center - hinge) * 2f;
                Vector3 previous = hinge + arm;
                for (int i = 1; i <= 16; i++)
                {
                    Vector3 next = hinge + Quaternion.AngleAxis(openAngle * i / 16f, Vector3.up) * arm;
                    Gizmos.DrawLine(previous, next);
                    previous = next;
                }
                Gizmos.DrawLine(hinge, previous);
            }
            else
            {
                Gizmos.DrawLine(center, center + slide);
                Gizmos.DrawWireSphere(center + slide, 0.15f);
            }
        }

        [UnityEditor.MenuItem("GameObject/Fog Demo/Swing Door", false, 10)]
        private static void CreateSwingDoor() => CreateTestDoor("Swing Door", DoorMode.Swing, 2f);

        [UnityEditor.MenuItem("GameObject/Fog Demo/Gate", false, 11)]
        private static void CreateGate() => CreateTestDoor("Gate", DoorMode.SlideUp, 4f);

        private static void CreateTestDoor(string title, DoorMode mode, float width)
        {
            const float height = 3f;
            const float wallWidth = 5f;
            Vector3 position = Vector3.zero;
            UnityEditor.SceneView view = UnityEditor.SceneView.lastActiveSceneView;
            if (view != null)
            {
                Transform eye = view.camera.transform;
                position = Physics.Raycast(eye.position, eye.forward, out RaycastHit hit, 1000f, ~0, QueryTriggerInteraction.Ignore) ? hit.point : view.pivot;
            }

            GameObject root = new GameObject(title);
            root.transform.position = position;
            float offset = (width + wallWidth) * 0.5f;
            CreateBlock("Wall Left", root.transform, new Vector3(-offset, height * 0.5f, 0f), new Vector3(wallWidth, height, 0.4f));
            CreateBlock("Wall Right", root.transform, new Vector3(offset, height * 0.5f, 0f), new Vector3(wallWidth, height, 0.4f));
            GameObject door = CreateBlock("Door", root.transform, new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, 0.15f));

            FogCollider fog = door.AddComponent<FogCollider>();
            fog.type = FogColliderType.MovingWall;
            FogDemoDoor motion = door.AddComponent<FogDemoDoor>();
            motion.mode = mode;
            if (mode != DoorMode.Swing) motion.duration = 1.5f;

            UnityEditor.Undo.RegisterCreatedObjectUndo(root, "Create " + title);
            UnityEditor.Selection.activeGameObject = door;
        }

        private static GameObject CreateBlock(string title, Transform parent, Vector3 position, Vector3 size)
        {
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = title;
            block.transform.SetParent(parent, false);
            block.transform.localPosition = position;
            block.transform.localScale = size;
            return block;
        }
        #endregion
#endif
    }
}
