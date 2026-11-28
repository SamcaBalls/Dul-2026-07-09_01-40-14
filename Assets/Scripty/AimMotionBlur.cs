using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Motion blur navíc při míření. Patří na kameru hráče (HeldGun ho tam přidá sám, když chybí).
// Za běhu si vytvoří vlastní globální Volume s Motion Blurem, jehož váhu řídí Request():
// váha 0 = platí jen normální Volume scény, 1 = plný blur z míření.
// Kdo chce blur, volá Request() každý snímek; když přestane, blur plynule zmizí.
// Kamera musí mít zapnutý Post Processing.
[RequireComponent(typeof(Camera))]
public class AimMotionBlur : MonoBehaviour
{
    [Tooltip("Jak rychle váha blur dohání požadovanou hodnotu.")]
    [SerializeField] private float smoothing = 10f;
    [Tooltip("Priorita Volume – musí být vyšší než Volumy ve scéně.")]
    [SerializeField] private float priority = 100f;

    private Volume volume;
    private MotionBlur blur;
    private float requestedWeight;
    private int requestFrame = -10;

    public static AimMotionBlur Get(Camera cam)
    {
        if (cam == null) return null;
        AimMotionBlur b = cam.GetComponent<AimMotionBlur>();
        return b != null ? b : cam.gameObject.AddComponent<AimMotionBlur>();
    }

    // intensity = síla blur při plném míření (0–1), weight = jak moc teď míří (0–1).
    public void Request(float intensity, float weight)
    {
        if (blur != null) blur.intensity.value = intensity;
        requestedWeight = weight;
        requestFrame = Time.frameCount;
    }

    private void Awake()
    {
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        blur = profile.Add<MotionBlur>(true);
        blur.mode.value = MotionBlurMode.CameraOnly;
        blur.quality.value = MotionBlurQuality.High;
        blur.intensity.value = 0f;

        GameObject go = new GameObject("AimMotionBlurVolume");
        go.transform.SetParent(transform, false);
        go.layer = VolumeLayer();

        volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = priority;
        volume.weight = 0f;
        volume.sharedProfile = profile;
        volume.enabled = false; // vypnutý Volume URP vůbec nevyhodnocuje
    }

    private void OnDestroy()
    {
        if (volume != null)
        {
            Destroy(volume.sharedProfile);
            Destroy(volume.gameObject);
        }
    }

    private void LateUpdate()
    {
        float target = requestFrame >= Time.frameCount - 1 ? requestedWeight : 0f;
        if (!volume.enabled && target <= 0f) return;

        float weight = Mathf.Lerp(volume.weight, target, 1f - Mathf.Exp(-smoothing * Time.deltaTime));
        if (target <= 0f && weight < 0.001f) weight = 0f;
        volume.weight = weight;
        volume.enabled = weight > 0f;
    }

    // Vrstva, kterou kamera bere v potaz pro Volumy (první z jejího Volume Masku).
    private int VolumeLayer()
    {
        UniversalAdditionalCameraData data = GetComponent<UniversalAdditionalCameraData>();
        int mask = data != null ? (int)data.volumeLayerMask : 1;
        for (int i = 0; i < 32; i++)
            if ((mask & (1 << i)) != 0) return i;
        return 0;
    }
}
