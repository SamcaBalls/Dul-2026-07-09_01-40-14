using UnityEngine;

// Plynulé přiblížení kamery (FOV). Patří na kameru hráče (HeldGun ho tam přidá sám, když chybí).
// Kdo chce zoom, volá Request() každý snímek; když přestane (např. zbraň se schovala),
// FOV se samo plynule vrátí na výchozí hodnotu.
[RequireComponent(typeof(Camera))]
public class CameraZoom : MonoBehaviour
{
    [Tooltip("Jak rychle FOV dohání požadovanou hodnotu (vyšší = svižnější).")]
    [SerializeField] private float smoothing = 14f;

    private Camera cam;
    private float baseFov;
    private float current;      // aktuální posun FOV
    private float requested;    // požadovaný posun FOV
    private int requestFrame = -10;
    private float extra;        // součet AddOffset() za tento snímek (bez vyhlazení)
    private float appliedExtra;

    public static CameraZoom Get(Camera cam)
    {
        if (cam == null) return null;
        CameraZoom z = cam.GetComponent<CameraZoom>();
        return z != null ? z : cam.gameObject.AddComponent<CameraZoom>();
    }

    // Posun FOV ve stupních (záporné = přiblížení). Platí jen pro tento snímek.
    public void Request(float fovDelta)
    {
        requested = fovDelta;
        requestFrame = Time.frameCount;
    }

    // Okamžitý posun FOV jen pro tento snímek, sčítá se se zoomem i s dalšími zdroji
    // (např. pulz s tepem z pilulky, „dýchání" při paranoie). Volat každý snímek.
    public void AddOffset(float fovDelta)
    {
        extra += fovDelta;
    }

    private void Awake()
    {
        cam = GetComponent<Camera>();
        baseFov = cam.fieldOfView;
    }

    private void OnDisable()
    {
        if (cam != null) cam.fieldOfView = baseFov;
        current = 0f;
        extra = appliedExtra = 0f;
    }

    private void LateUpdate()
    {
        float target = requestFrame >= Time.frameCount - 1 ? requested : 0f;
        float e = extra;
        extra = 0f;
        if (current == target && e == appliedExtra) return; // ustálené → FOV už sedí

        current = Mathf.Lerp(current, target, 1f - Mathf.Exp(-smoothing * Time.deltaTime));
        if (Mathf.Abs(current - target) < 0.01f) current = target;
        appliedExtra = e;
        cam.fieldOfView = baseFov + current + e;
    }
}
