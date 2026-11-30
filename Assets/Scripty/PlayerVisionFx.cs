using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Společný post-processing „ze hlavy hráče" (paranoia, pilulka…). Patří na kameru hráče,
// když na ní není, přidá se sám při prvním Request().
//
// Každý efekt volá Request() každý snímek (z Update) a hodnoty se SČÍTAJÍ – dva zdroje
// (paranoia + pilulka) se tak nepřebíjí, jak by se to stalo se dvěma Volumy se stejnými overridy.
// Když nikdo nic nechce, Volume se vypne.
[DefaultExecutionOrder(1000)]
public class PlayerVisionFx : MonoBehaviour
{
    public static PlayerVisionFx Instance { get; private set; }

    [Tooltip("Priorita Volume – musí být vyšší než Volumy ve scéně.")]
    [SerializeField] private float volumePriority = 90f;
    [Tooltip("Měkkost okraje viněty.")]
    [SerializeField, Range(0.01f, 1f)] private float vignetteSmoothness = 0.5f;

    // Součty požadavků za tento snímek.
    private float vignette, chromatic, lens, exposure, saturation, grain;

    private Volume volume;
    private Vignette vignetteFx;
    private ChromaticAberration chromaticFx;
    private LensDistortion lensFx;
    private ColorAdjustments colorFx;
    private FilmGrain grainFx;

    // Přidá efekty pro tento snímek. Všechny hodnoty se sčítají s ostatními zdroji.
    //  vignette, chromatic, grain 0–1 · lens -1..1 (záporné = „boule") · exposure v EV · saturation -100..100
    public static void Request(float vignette = 0f, float chromatic = 0f, float lens = 0f,
        float exposure = 0f, float saturation = 0f, float grain = 0f)
    {
        PlayerVisionFx fx = Get();
        if (fx == null) return;
        fx.vignette += vignette;
        fx.chromatic += chromatic;
        fx.lens += lens;
        fx.exposure += exposure;
        fx.saturation += saturation;
        fx.grain += grain;
    }

    private static PlayerVisionFx Get()
    {
        if (Instance != null) return Instance;
        Camera cam = Camera.main;
        if (cam == null) return null;
        PlayerVisionFx fx = cam.GetComponent<PlayerVisionFx>();
        return fx != null ? fx : cam.gameObject.AddComponent<PlayerVisionFx>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (volume != null)
        {
            Destroy(volume.sharedProfile);
            Destroy(volume.gameObject);
        }
    }

    // Po všech Update – požadavky tohoto snímku jsou sečtené.
    private void LateUpdate()
    {
        bool any = vignette > 0.001f || chromatic > 0.001f || Mathf.Abs(lens) > 0.001f ||
                   Mathf.Abs(exposure) > 0.001f || Mathf.Abs(saturation) > 0.01f || grain > 0.001f;

        if (!any)
        {
            if (volume != null) volume.enabled = false; // vypnutý Volume URP nevyhodnocuje
        }
        else
        {
            if (volume == null) CreateVolume();

            // Override jen u efektů, které někdo chce – jinak by nula přebila vinětu/barvy scény.
            Set(vignetteFx.intensity, Mathf.Clamp01(vignette));
            Set(chromaticFx.intensity, Mathf.Clamp01(chromatic));
            Set(lensFx.intensity, Mathf.Clamp(lens, -1f, 1f));
            Set(colorFx.postExposure, exposure);
            Set(colorFx.saturation, Mathf.Clamp(saturation, -100f, 100f));
            Set(grainFx.intensity, Mathf.Clamp01(grain));
            volume.enabled = true;
        }

        vignette = chromatic = lens = exposure = saturation = grain = 0f;
    }

    private static void Set(VolumeParameter<float> p, float value)
    {
        p.overrideState = Mathf.Abs(value) > 0.0001f;
        p.value = value;
    }

    private void CreateVolume()
    {
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        vignetteFx = profile.Add<Vignette>();
        vignetteFx.smoothness.Override(vignetteSmoothness);
        chromaticFx = profile.Add<ChromaticAberration>();
        lensFx = profile.Add<LensDistortion>();
        colorFx = profile.Add<ColorAdjustments>();
        grainFx = profile.Add<FilmGrain>();

        Camera cam = GetComponent<Camera>();
        GameObject go = new GameObject("PlayerVisionFxVolume");
        go.transform.SetParent(transform, false);
        go.layer = VolumeLayer(cam);

        volume = go.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = volumePriority;
        volume.weight = 1f;
        volume.sharedProfile = profile;
    }

    // Vrstva, kterou kamera bere v potaz pro Volumy (první z jejího Volume Masku).
    private static int VolumeLayer(Camera cam)
    {
        UniversalAdditionalCameraData data = cam != null ? cam.GetComponent<UniversalAdditionalCameraData>() : null;
        int mask = data != null ? (int)data.volumeLayerMask : 1;
        for (int i = 0; i < 32; i++)
            if ((mask & (1 << i)) != 0) return i;
        return 0;
    }
}
