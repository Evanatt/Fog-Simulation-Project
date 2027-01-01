using UnityEngine;

namespace FogSimulation.Demo
{
    public class FogDemoOrbitCam : MonoBehaviour
    {
        [Header("Target")] public Transform target;

        [Header("Offsets")]
        public Vector3 pivotOffset = new Vector3(0f, 1.7f, 0f);
        public Vector3 camOffset = new Vector3(0f, 0f, -3.5f);

        [Header("Mouse")]
        public float horizontalSpeed = 6f;
        public float verticalSpeed = 6f;
        public float maxVerticalAngle = 30f;
        public float minVerticalAngle = -60f;
        public float rotationSmoothTime = 0.08f;

        [Header("Environment Collision")]
        public float cameraRadius = 0.2f;
        public LayerMask collisionMask = ~0;

        private float _h, _v, _tH, _tV, _velH, _velV;
        private Vector3 _pivotVel, _camVel, _posVel;
        private Vector3 _smoothPivot, _smoothCam;
        private Camera _cam;

        void Awake()
        {
            _cam = GetComponent<Camera>();
            if (target != null) _h = _tH = target.eulerAngles.y;
            _smoothPivot = pivotOffset; _smoothCam = camOffset;
        }

        void Update()
        {
            _tH += Input.GetAxis("Mouse X") * horizontalSpeed;
            _tV += Input.GetAxis("Mouse Y") * verticalSpeed;
            _tV = Mathf.Clamp(_tV, minVerticalAngle, maxVerticalAngle);
        }

        void LateUpdate()
        {
            if (target == null) return;
            _h = Mathf.SmoothDampAngle(_h, _tH, ref _velH, rotationSmoothTime);
            _v = Mathf.SmoothDampAngle(_v, _tV, ref _velV, rotationSmoothTime);

            _smoothPivot = Vector3.SmoothDamp(_smoothPivot, pivotOffset, ref _pivotVel, 0.05f);
            _smoothCam = Vector3.SmoothDamp(_smoothCam, camOffset, ref _camVel, 0.05f);

            Quaternion yaw = Quaternion.Euler(0, _h, 0);
            Quaternion aim = Quaternion.Euler(-_v, _h, 0);

            Vector3 basePos = target.position + yaw * _smoothPivot;
            Vector3 ideal = basePos + aim * _smoothCam;

            Vector3 dir = ideal - basePos;
            if (Physics.SphereCast(basePos, cameraRadius, dir.normalized, out RaycastHit hit,
                                   dir.magnitude, collisionMask, QueryTriggerInteraction.Ignore))
                ideal = basePos + dir.normalized * hit.distance;

            transform.position = Vector3.SmoothDamp(transform.position, ideal, ref _posVel, 0.05f);
            transform.rotation = aim;
        }
    }
}
