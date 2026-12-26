using UnityEngine;

// This class corresponds to the 3rd person camera features.
// FINAL FIX: Camera is 100% independent from player rotation.
// No auto-follow, no tracking, no feedback loop. Only mouse/joystick input.
public class ThirdPersonOrbitCamBasic : MonoBehaviour
{
    [Header("Referencias")]
    public Transform player;

    [Header("Offsets")]
    public Vector3 pivotOffset = new Vector3(0.0f, 1.7f, 0.0f);
    public Vector3 camOffset = new Vector3(0.0f, 0.0f, -3.0f);

    [Header("Suavizado de Rotación (Inercia)")]
    [Tooltip("Mayor = más inercia. 0.05 = muy reactivo, 0.2 = muy suave.")]
    public float rotationSmoothTime = 0.1f;
    public float horizontalAimingSpeed = 6f;
    public float verticalAimingSpeed = 6f;
    public float maxVerticalAngle = 30f;
    public float minVerticalAngle = -60f;

    [Header("Transición de Offsets (1ra/3ra persona)")]
    public float smooth = 10f;

    [Header("Colisión")]
    public float cameraRadius = 0.2f;
    public LayerMask collisionMask = ~0;

    [Header("Inputs")]
    public string XAxis = "Analog X";
    public string YAxis = "Analog Y";

    // --- Estado interno ---
    private float angleH = 0;
    private float angleV = 0;
    private float targetAngleH = 0;
    private float targetAngleV = 0;
    private float rotVelH = 0;
    private float rotVelV = 0;
    private Vector3 pivotVelocity = Vector3.zero;
    private Vector3 camOffsetVelocity = Vector3.zero;
    private float fovVelocity = 0f;

    private Transform cam;
    private Vector3 smoothPivotOffset;
    private Vector3 smoothCamOffset;
    private Vector3 targetPivotOffset;
    private Vector3 targetCamOffset;
    private float defaultFOV;
    private float targetFOV;
    private float targetMaxVerticalAngle;
    private bool isCustomOffset;

    public float GetH => angleH;

    void Awake()
    {
        cam = transform;

        // Inicializar ángulos con la rotación actual del jugador
        angleH = player.eulerAngles.y;
        targetAngleH = angleH;
        angleV = 0f;
        targetAngleV = 0f;

        smoothPivotOffset = pivotOffset;
        smoothCamOffset = camOffset;
        defaultFOV = cam.GetComponent<Camera>().fieldOfView;

        ResetTargetOffsets();
        ResetFOV();
        ResetMaxVerticalAngle();

        if (camOffset.y > 0)
            Debug.LogWarning("Vertical Cam Offset (Y) will be ignored during collisions!\n" +
                "It is recommended to set all vertical offset in Pivot Offset.");
    }

    void Update()
    {
        // 1. MOUSE INPUT (sin threshold, respuesta directa)
        float mouseX = Input.GetAxis("Mouse X");
        float mouseY = Input.GetAxis("Mouse Y");

        targetAngleH += mouseX * horizontalAimingSpeed;
        targetAngleV += mouseY * verticalAimingSpeed;

        // 2. JOYSTICK INPUT (con threshold para evitar drift)
        float joyX = Input.GetAxis(XAxis);
        float joyY = Input.GetAxis(YAxis);

        if (Mathf.Abs(joyX) > 0.1f || Mathf.Abs(joyY) > 0.1f)
        {
            targetAngleH += joyX * 60 * horizontalAimingSpeed * Time.deltaTime;
            targetAngleV += joyY * 60 * verticalAimingSpeed * Time.deltaTime;
        }

        // Limitar ángulo vertical
        targetAngleV = Mathf.Clamp(targetAngleV, minVerticalAngle, targetMaxVerticalAngle);
    }

    void LateUpdate()
    {
        if (player == null) return;

        // 3. SUAVIZAR ROTACIÓN (inercia de la cámara)
        angleH = Mathf.SmoothDampAngle(angleH, targetAngleH, ref rotVelH, rotationSmoothTime);
        angleV = Mathf.SmoothDampAngle(angleV, targetAngleV, ref rotVelV, rotationSmoothTime);

        // 4. SUAVIZAR OFFSETS (para transiciones aim mode)
        smoothPivotOffset = Vector3.SmoothDamp(smoothPivotOffset, targetPivotOffset, ref pivotVelocity, Mathf.Max(0.01f, 1f / smooth));
        smoothCamOffset = Vector3.SmoothDamp(smoothCamOffset, targetCamOffset, ref camOffsetVelocity, Mathf.Max(0.01f, 1f / smooth));

        // 5. Calcular rotación de la cámara
        Quaternion camYRotation = Quaternion.Euler(0, angleH, 0);
        Quaternion aimRotation = Quaternion.Euler(-angleV, angleH, 0);

        // 6. Calcular posición de la cámara (SIEMPRE anclada al jugador)
        Vector3 baseTempPosition = player.position + camYRotation * smoothPivotOffset;
        Vector3 idealCamPos = baseTempPosition + aimRotation * smoothCamOffset;

        // 7. Sistema de colisión (acercar cámara si hay pared)
        Vector3 direction = idealCamPos - baseTempPosition;
        bool collided = Physics.SphereCast(baseTempPosition, cameraRadius, direction, out RaycastHit hit, direction.magnitude, collisionMask);

        Vector3 finalCamPos = idealCamPos;
        if (collided)
        {
            finalCamPos = hit.point + direction.normalized * cameraRadius;
            if (isCustomOffset)
                targetCamOffset = Vector3.zero;
        }
        else if (isCustomOffset && targetCamOffset.sqrMagnitude < camOffset.sqrMagnitude)
        {
            targetCamOffset = camOffset;
        }

        // 8. POSICIÓN DIRECTA (sin suavizado de posición)
        transform.position = finalCamPos;

        // 9. ROTACIÓN DIRECTA (sin Slerp adicional, ya está suavizada en angleH/angleV)
        transform.rotation = aimRotation;

        // 10. SUAVIZAR FOV
        float currentFOV = cam.GetComponent<Camera>().fieldOfView;
        cam.GetComponent<Camera>().fieldOfView = Mathf.SmoothDamp(currentFOV, targetFOV, ref fovVelocity, 0.2f);
    }

    // --- MÉTODOS PÚBLICOS (API original mantenida) ---

    public void SetTargetOffsets(Vector3 newPivotOffset, Vector3 newCamOffset)
    {
        targetPivotOffset = newPivotOffset;
        targetCamOffset = newCamOffset;
        isCustomOffset = true;
    }

    public void ResetTargetOffsets()
    {
        targetPivotOffset = pivotOffset;
        targetCamOffset = camOffset;
        isCustomOffset = false;
    }

    public void ResetYCamOffset()
    {
        targetCamOffset.y = camOffset.y;
    }

    public void SetYCamOffset(float y)
    {
        targetCamOffset.y = y;
    }

    public void SetXCamOffset(float x)
    {
        targetCamOffset.x = x;
    }

    public void SetFOV(float customFOV)
    {
        this.targetFOV = customFOV;
    }

    public void ResetFOV()
    {
        this.targetFOV = defaultFOV;
    }

    public void SetMaxVerticalAngle(float angle)
    {
        this.targetMaxVerticalAngle = angle;
    }

    public void ResetMaxVerticalAngle()
    {
        this.targetMaxVerticalAngle = maxVerticalAngle;
    }

    public float GetCurrentPivotMagnitude(Vector3 finalPivotOffset)
    {
        return Mathf.Abs((finalPivotOffset - smoothPivotOffset).magnitude);
    }
}