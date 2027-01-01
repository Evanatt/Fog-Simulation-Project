using UnityEngine;

namespace FogSimulation.Demo
{
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(CapsuleCollider))]
    public class FogDemoPlayer : MonoBehaviour
    {
        [Header("Move")]
        public float walkSpeed = 4f;
        public float runSpeed = 8f;
        public KeyCode runKey = KeyCode.LeftShift;

        [Header("Jump")]
        public float jumpForce = 6f;
        public KeyCode jumpKey = KeyCode.Space;
        public float groundCheck = 0.35f;
        public LayerMask groundMask = ~0;

        [Header("Camera")]
        public Transform cameraTransform;

        private Rigidbody _rb;
        private CapsuleCollider _cap;
        private bool _wasGrounded = true;
        private float _lastVy;
        private float _coyote, _jumpBuffer;
        private const float COYOTE = 0.12f, BUFFER = 0.12f;


        private Vector2 _inputDir;
        private bool _wantJump;
        private bool _isRunning;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _cap = GetComponent<CapsuleCollider>();
            _rb.freezeRotation = true;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            if (cameraTransform == null && Camera.main != null)
                cameraTransform = Camera.main.transform;
        }

        void Update()
        {

            _inputDir = new Vector2(
                Input.GetAxisRaw("Horizontal"),
                Input.GetAxisRaw("Vertical")
            ).normalized;

            _isRunning = Input.GetKey(runKey);
            _wantJump = Input.GetKeyDown(jumpKey);

            bool grounded = Grounded();
            if (grounded) _coyote = COYOTE; else _coyote -= Time.deltaTime;
            if (_wantJump) _jumpBuffer = BUFFER; else _jumpBuffer -= Time.deltaTime;
        }

        void FixedUpdate()
        {
            bool grounded = Grounded();


            Vector3 fwd = cameraTransform ? cameraTransform.forward : Vector3.forward;
            Vector3 right = cameraTransform ? cameraTransform.right : Vector3.right;
            fwd.y = 0f; fwd.Normalize(); right.y = 0f; right.Normalize();

            Vector3 moveDir = (fwd * _inputDir.y + right * _inputDir.x);
            float speed = _isRunning ? runSpeed : walkSpeed;
            Vector3 targetVelocity = moveDir * speed;


            targetVelocity.y = _rb.linearVelocity.y;

            if (_jumpBuffer > 0f && _coyote > 0f)
            {
                targetVelocity.y = jumpForce;
                _jumpBuffer = 0f; _coyote = 0f;
            }

            _rb.linearVelocity = targetVelocity;

            if (moveDir.sqrMagnitude > 0.01f)
            {
                Quaternion look = Quaternion.LookRotation(moveDir);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, Time.fixedDeltaTime * 10f);
            }


            if (!_wasGrounded && grounded && _lastVy < -2f)
            {
                float strength = Mathf.Clamp(-_lastVy / 8f, 0.4f, 2.0f);
                Vector3 feet = new Vector3(transform.position.x, _cap.bounds.min.y, transform.position.z);
                FogController.TriggerSplat(feet, strength);
            }

            _wasGrounded = grounded;
            _lastVy = _rb.linearVelocity.y;
        }

        bool Grounded()
        {
            Vector3 origin = new Vector3(transform.position.x, _cap.bounds.min.y + 0.1f, transform.position.z);
            return Physics.Raycast(origin, Vector3.down, 0.1f + groundCheck, groundMask,
                                   QueryTriggerInteraction.Ignore);
        }
    }
}
