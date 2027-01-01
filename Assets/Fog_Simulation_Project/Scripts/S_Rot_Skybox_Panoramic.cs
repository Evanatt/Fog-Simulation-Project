using UnityEngine;

namespace FogSimulation.Demo
{
    public class SkyboxRotator : MonoBehaviour
    {
        [Tooltip("Skybox material to rotate. If it is empty, RenderSettings.skybox is used.")]
        [SerializeField] private Material skyboxMaterial;

        [Tooltip("Rotation speed in degrees per second.")]
        [SerializeField] private float rotationSpeed = 2f;

        [Tooltip("Sets _Rotation back to 0 when this component is disabled.")]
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
}
