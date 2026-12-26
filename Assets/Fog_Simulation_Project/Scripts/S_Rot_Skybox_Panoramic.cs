using UnityEngine;

public class SkyboxRotator : MonoBehaviour
{
    [Tooltip("Material del skybox a rotar. Si se deja vacío, toma RenderSettings.skybox")]
    [SerializeField] private Material skyboxMaterial;

    [Tooltip("Velocidad de rotación en grados por segundo")]
    [SerializeField] private float rotationSpeed = 2f;

    [Tooltip("Si está activo, reinicia _Rotation a 0 al detener el juego en el Editor")]
    [SerializeField] private bool resetOnDisable = true;

    private static readonly int RotationPropertyId = Shader.PropertyToID("_Rotation");
    private float currentRotation;

    private Material TargetMaterial => skyboxMaterial != null ? skyboxMaterial : RenderSettings.skybox;

    private void OnEnable()
    {
        Material mat = TargetMaterial;
        if (mat != null && mat.HasProperty(RotationPropertyId))
        {
            currentRotation = mat.GetFloat(RotationPropertyId);
        }
    }

    private void Update()
    {
        Material mat = TargetMaterial;
        if (mat == null || !mat.HasProperty(RotationPropertyId))
        {
            return;
        }

        currentRotation = (currentRotation + rotationSpeed * Time.deltaTime) % 360f;
        if (currentRotation < 0f)
        {
            currentRotation += 360f;
        }

        mat.SetFloat(RotationPropertyId, currentRotation);
    }

    private void OnDisable()
    {
        if (!resetOnDisable)
        {
            return;
        }

        Material mat = TargetMaterial;
        if (mat != null && mat.HasProperty(RotationPropertyId))
        {
            mat.SetFloat(RotationPropertyId, 0f);
        }
    }
}