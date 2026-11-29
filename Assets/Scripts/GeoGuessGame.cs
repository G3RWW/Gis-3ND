using System.Collections.Generic;
using Esri.ArcGISMapsSDK.Components;
using Esri.ArcGISMapsSDK.Utils.GeoCoord;
using Esri.GameEngine.Elevation;
using Esri.GameEngine.Geometry;
using Esri.GameEngine.Layers;
using Esri.GameEngine.Map;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// "GeoSpėk" – a tiny GeoGuessr-style game built on the ArcGIS Maps SDK for Unity.
///
/// Round flow:
///   1. Explore – the camera is dropped at a random place on a 3D globe
///      (imagery + terrain + OSM 3D buildings). Drag the mouse to look around.
///   2. Guess   – the camera flies up to space. Rotate/zoom the globe and click
///      where you think you were.
///   3. Result  – both points are shown with the distance (km) and the score.
///
/// Everything (map, camera, UI) is created from code, so the scene only needs
/// a Main Camera. If no GeoGuessGame exists in the scene, one is added
/// automatically on play.
/// </summary>
public class GeoGuessGame : MonoBehaviour
{
    enum Phase { Explore, Guess, Result, Final }

    [Tooltip("ArcGIS Location Platform API key. Leave empty to read Assets/Resources/ArcGISApiKey.txt")]
    public string APIKey = "";

    [Tooltip("Rounds per game")]
    public int Rounds = 5;

    [Tooltip("Max score for a single round")]
    public int MaxRoundScore = 5000;

    const string ElevationUrl =
        "https://elevation3d.arcgis.com/arcgis/rest/services/WorldElevation3D/Terrain3D/ImageServer";
    const string BuildingsUrl =
        "https://basemaps3d.arcgis.com/arcgis/rest/services/OpenStreetMap3D_Buildings_v1/SceneServer";

    const double EarthRadiusKm = 6371.0;
    const double GuessViewAltitude = 12_000_000; // m

    ArcGISMapComponent map;
    ArcGISLocationComponent cameraLocation;
    ArcGISCameraControllerComponent cameraController;
    Camera cam;

    Phase phase;
    int round;
    int totalScore;
    readonly List<GeoLocation> deck = new List<GeoLocation>();
    GeoLocation current;

    // explore-look state
    double heading, pitch = 80;
    float defaultFov;

    // guess state
    bool hasGuess;
    double guessLon, guessLat;
    Vector2 mouseDownPos;
    double lastDistanceKm;
    int lastScore;

    GameObject guessMarker, actualMarker;
    string toast;
    float toastUntil;

    readonly List<Rect> guiRects = new List<Rect>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (FindFirstObjectByType<GeoGuessGame>() == null)
            new GameObject("GeoGuessGame").AddComponent<GeoGuessGame>();
    }

    void Start()
    {
        if (string.IsNullOrWhiteSpace(APIKey))
        {
            var keyAsset = Resources.Load<TextAsset>("ArcGISApiKey");
            if (keyAsset != null) APIKey = keyAsset.text.Trim();
        }
        if (string.IsNullOrWhiteSpace(APIKey))
            Debug.LogWarning("GeoGuessGame: no ArcGIS API key. Put it in the inspector or Assets/Resources/ArcGISApiKey.txt");

        CreateMapComponent();
        CreateCamera();
        CreateMap();

        guessMarker = CreateMarker("GuessMarker", new Color(0.15f, 0.55f, 1f));
        actualMarker = CreateMarker("ActualMarker", new Color(1f, 0.25f, 0.2f));

        NewGame();
    }

    // ------------------------------------------------------------------ setup

    void CreateMapComponent()
    {
        map = FindFirstObjectByType<ArcGISMapComponent>();
        if (map == null)
            map = new GameObject("ArcGISMap").AddComponent<ArcGISMapComponent>();

        map.OriginPosition = new ArcGISPoint(0, 0, 0, ArcGISSpatialReference.WGS84());
        map.MapType = ArcGISMapType.Global;
        map.APIKey = APIKey;
        map.MeshCollidersEnabled = true; // needed to click on the globe
    }

    void CreateCamera()
    {
        cam = Camera.main;
        if (cam == null)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            cam = go.AddComponent<Camera>();
        }
        defaultFov = cam.fieldOfView;

        var camGo = cam.gameObject;
        camGo.transform.SetParent(map.transform, false);

        if (!camGo.TryGetComponent<ArcGISCameraComponent>(out _))
            camGo.AddComponent<ArcGISCameraComponent>();
        if (!camGo.TryGetComponent(out cameraController))
            cameraController = camGo.AddComponent<ArcGISCameraControllerComponent>();
        if (!camGo.TryGetComponent<ArcGISRebaseComponent>(out _))
            camGo.AddComponent<ArcGISRebaseComponent>();
        if (!camGo.TryGetComponent(out cameraLocation))
            cameraLocation = camGo.AddComponent<ArcGISLocationComponent>();

        cameraController.enabled = false;
    }

    void CreateMap()
    {
        var arcGISMap = new ArcGISMap(map.MapType);
        arcGISMap.Basemap = new ArcGISBasemap(ArcGISBasemapStyle.ArcGISImagery, APIKey);
        arcGISMap.Elevation = new ArcGISMapElevation(
            new ArcGISImageElevationSource(ElevationUrl, "Elevation", ""));

        var buildings = new ArcGIS3DObjectSceneLayer(BuildingsUrl, "OSM 3D Buildings", 1.0f, true, APIKey);
        arcGISMap.Layers.Add(buildings);

        map.View.Map = arcGISMap;
    }

    GameObject CreateMarker(string name, Color color)
    {
        // Root carries the geographic position; the child sphere is scaled freely.
        var root = new GameObject(name);
        root.transform.SetParent(map.transform, false);
        root.AddComponent<ArcGISLocationComponent>();

        var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(sphere.GetComponent<Collider>()); // never block globe raycasts
        sphere.transform.SetParent(root.transform, false);
        var rend = sphere.GetComponent<Renderer>();
        rend.material.color = color;
        if (rend.material.HasProperty("_EmissionColor"))
        {
            rend.material.EnableKeyword("_EMISSION");
            rend.material.SetColor("_EmissionColor", color * 0.8f);
        }

        root.SetActive(false);
        return root;
    }

    // ------------------------------------------------------------- game flow

    void NewGame()
    {
        deck.Clear();
        deck.AddRange(GeoLocations.All);
        for (int i = deck.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }
        round = 0;
        totalScore = 0;
        StartRound();
    }

    void StartRound()
    {
        current = deck[round % deck.Count];
        round++;
        hasGuess = false;
        guessMarker.SetActive(false);
        actualMarker.SetActive(false);

        heading = current.Heading;
        pitch = 80;
        cam.fieldOfView = defaultFov;
        cameraController.enabled = false;
        cameraLocation.Position = new ArcGISPoint(current.Longitude, current.Latitude, current.Altitude,
            ArcGISSpatialReference.WGS84());
        ApplyLook();

        phase = Phase.Explore;
    }

    void EnterGuess()
    {
        phase = Phase.Guess;
        cam.fieldOfView = defaultFov;
        // Look straight down at Europe from space; the player rotates the globe from there.
        cameraLocation.Position = new ArcGISPoint(20, 35, GuessViewAltitude, ArcGISSpatialReference.WGS84());
        cameraLocation.Rotation = new ArcGISRotation(0, 0, 0);
        cameraController.enabled = true;
    }

    void ConfirmGuess()
    {
        if (!hasGuess) { ShowToast("Pirma spustelėkite ant Žemės rutulio!"); return; }

        lastDistanceKm = HaversineKm(guessLat, guessLon, current.Latitude, current.Longitude);
        lastScore = Mathf.RoundToInt((float)(MaxRoundScore * System.Math.Exp(-lastDistanceKm / 2000.0)));
        totalScore += lastScore;

        PlaceMarker(actualMarker, current.Longitude, current.Latitude);

        // Frame both points: hover above their midpoint, higher for larger distances.
        double midLon = MidLongitude(guessLon, current.Longitude);
        double midLat = (guessLat + current.Latitude) * 0.5;
        double alt = System.Math.Clamp(lastDistanceKm * 1000 * 2.2, 400_000, GuessViewAltitude);
        cameraController.enabled = false;
        cameraLocation.Position = new ArcGISPoint(midLon, midLat, alt, ArcGISSpatialReference.WGS84());
        cameraLocation.Rotation = new ArcGISRotation(0, 0, 0);
        cameraController.enabled = true;

        phase = Phase.Result;
    }

    void NextRound()
    {
        if (round >= Rounds) { phase = Phase.Final; cameraController.enabled = true; return; }
        StartRound();
    }

    // ---------------------------------------------------------------- update

    void Update()
    {
        var mouse = Mouse.current;
        var kb = Keyboard.current;
        if (mouse == null) return;

        Vector2 mpos = mouse.position.ReadValue();
        bool overGui = IsOverGui(mpos);

        switch (phase)
        {
            case Phase.Explore:
                if (!overGui && (mouse.leftButton.isPressed || mouse.rightButton.isPressed))
                {
                    Vector2 d = mouse.delta.ReadValue();
                    float sens = 0.15f * cam.fieldOfView / defaultFov;
                    heading = (heading + d.x * sens + 360) % 360;
                    pitch = System.Math.Clamp(pitch - d.y * sens, 10, 120);
                    ApplyLook();
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (!overGui && Mathf.Abs(scroll) > 0.01f)
                    cam.fieldOfView = Mathf.Clamp(cam.fieldOfView - Mathf.Sign(scroll) * 4f, 15f, 80f);
                if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
                    EnterGuess();
                break;

            case Phase.Guess:
                if (mouse.leftButton.wasPressedThisFrame) mouseDownPos = mpos;
                // A click (not a drag that rotates the globe) places the guess.
                if (!overGui && mouse.leftButton.wasReleasedThisFrame &&
                    (mpos - mouseDownPos).sqrMagnitude < 25f)
                    TryPlaceGuess(mpos);
                if (kb != null && kb.enterKey.wasPressedThisFrame) ConfirmGuess();
                break;

            case Phase.Result:
                if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
                    NextRound();
                break;
        }

        ScaleMarker(guessMarker);
        ScaleMarker(actualMarker);
    }

    void ApplyLook()
    {
        cameraLocation.Rotation = new ArcGISRotation(heading, pitch, 0);
    }

    void TryPlaceGuess(Vector2 screenPos)
    {
        var ray = cam.ScreenPointToRay(screenPos);
        if (!Physics.Raycast(ray, out var hit, float.MaxValue))
        {
            ShowToast("Spustelėkite ant Žemės paviršiaus");
            return;
        }

        var engineGeo = map.EngineToGeographic(hit.point);
        var wgs = ArcGISGeometryEngine.Project(engineGeo, ArcGISSpatialReference.WGS84()) as ArcGISPoint;
        if (wgs == null) wgs = engineGeo;

        guessLon = wgs.X;
        guessLat = wgs.Y;
        hasGuess = true;
        PlaceMarker(guessMarker, guessLon, guessLat);
    }

    void PlaceMarker(GameObject marker, double lon, double lat)
    {
        marker.SetActive(true);
        marker.GetComponent<ArcGISLocationComponent>().Position =
            new ArcGISPoint(lon, lat, 0, ArcGISSpatialReference.WGS84());
    }

    void ScaleMarker(GameObject marker)
    {
        if (!marker.activeSelf) return;
        // Keep a roughly constant on-screen size regardless of camera altitude.
        var child = marker.transform.GetChild(0);
        float dist = Vector3.Distance(cam.transform.position, child.position);
        child.localScale = Vector3.one * Mathf.Max(dist * 0.02f, 20f);
    }

    // ------------------------------------------------------------------- GUI

    void OnGUI()
    {
        guiRects.Clear();
        var box = new GUIStyle(GUI.skin.box) { fontSize = 18, alignment = TextAnchor.MiddleLeft, wordWrap = true };
        var big = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, wordWrap = true };
        var btn = new GUIStyle(GUI.skin.button) { fontSize = 20 };
        var lbl = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true };

        Panel(new Rect(10, 10, 300, 40), $"Raundas {Mathf.Min(round, Rounds)}/{Rounds}   Taškai: {totalScore}", box);

        float w = 420, h;
        Rect r;
        switch (phase)
        {
            case Phase.Explore:
                h = 130;
                r = new Rect(Screen.width - w - 10, 10, w, h);
                Area(r);
                GUILayout.Label("Kur jūs esate?", big);
                GUILayout.Label("Tempkite pele – apsidairyti, ratukas – priartinti.", lbl);
                if (GUILayout.Button("Spėti vietą  [Space]", btn)) EnterGuess();
                GUILayout.EndArea();
                break;

            case Phase.Guess:
                h = 150;
                r = new Rect(Screen.width - w - 10, 10, w, h);
                Area(r);
                GUILayout.Label("Spustelėkite ant gaublio", big);
                GUILayout.Label("Tempkite – sukti gaublį, ratukas – artinti.", lbl);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("← Grįžti", btn)) StartRoundView();
                GUI.enabled = hasGuess;
                if (GUILayout.Button("Patvirtinti  [Enter]", btn)) ConfirmGuess();
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                GUILayout.EndArea();
                break;

            case Phase.Result:
                h = 190;
                r = new Rect((Screen.width - w) / 2, Screen.height - h - 20, w, h);
                Area(r);
                GUILayout.Label(current.Name, big);
                GUILayout.Label($"Atstumas: {lastDistanceKm:N0} km", lbl);
                GUILayout.Label($"Taškai už raundą: {lastScore} / {MaxRoundScore}", lbl);
                GUILayout.Label("Mėlyna – jūsų spėjimas, raudona – tikra vieta.", lbl);
                if (GUILayout.Button(round >= Rounds ? "Rezultatai" : "Kitas raundas  [Space]", btn)) NextRound();
                GUILayout.EndArea();
                break;

            case Phase.Final:
                h = 170;
                r = new Rect((Screen.width - w) / 2, (Screen.height - h) / 2, w, h);
                Area(r);
                GUILayout.Label("Žaidimas baigtas!", big);
                GUILayout.Label($"Iš viso: {totalScore} / {Rounds * MaxRoundScore} taškų", lbl);
                GUILayout.Label(Rating(), lbl);
                if (GUILayout.Button("Žaisti dar kartą", btn)) NewGame();
                GUILayout.EndArea();
                break;
        }

        if (!string.IsNullOrEmpty(toast) && Time.time < toastUntil)
            Panel(new Rect((Screen.width - 360) / 2f, 60, 360, 40), toast, box);
    }

    // Returning from guess view to look at the place again (keeps the same location).
    void StartRoundView()
    {
        cameraController.enabled = false;
        cameraLocation.Position = new ArcGISPoint(current.Longitude, current.Latitude, current.Altitude,
            ArcGISSpatialReference.WGS84());
        ApplyLook();
        phase = Phase.Explore;
    }

    void Area(Rect r)
    {
        guiRects.Add(r);
        GUI.Box(r, GUIContent.none);
        GUILayout.BeginArea(new Rect(r.x + 10, r.y + 6, r.width - 20, r.height - 12));
    }

    void Panel(Rect r, string text, GUIStyle style)
    {
        guiRects.Add(r);
        GUI.Box(r, text, style);
    }

    bool IsOverGui(Vector2 screenPos)
    {
        var guiPos = new Vector2(screenPos.x, Screen.height - screenPos.y);
        foreach (var r in guiRects)
            if (r.Contains(guiPos)) return true;
        return false;
    }

    void ShowToast(string msg)
    {
        toast = msg;
        toastUntil = Time.time + 2.5f;
    }

    string Rating()
    {
        float p = totalScore / (float)(Rounds * MaxRoundScore);
        if (p > 0.85f) return "Tikras geografas!";
        if (p > 0.6f) return "Puikiai!";
        if (p > 0.35f) return "Neblogai.";
        return "Reikia daugiau keliauti :)";
    }

    // ------------------------------------------------------------------ math

    static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        double d2r = System.Math.PI / 180.0;
        double dLat = (lat2 - lat1) * d2r;
        double dLon = (lon2 - lon1) * d2r;
        double a = System.Math.Sin(dLat / 2) * System.Math.Sin(dLat / 2) +
                   System.Math.Cos(lat1 * d2r) * System.Math.Cos(lat2 * d2r) *
                   System.Math.Sin(dLon / 2) * System.Math.Sin(dLon / 2);
        return 2 * EarthRadiusKm * System.Math.Asin(System.Math.Min(1.0, System.Math.Sqrt(a)));
    }

    static double MidLongitude(double a, double b)
    {
        double diff = b - a;
        if (diff > 180) diff -= 360;
        if (diff < -180) diff += 360;
        double mid = a + diff / 2;
        if (mid > 180) mid -= 360;
        if (mid < -180) mid += 360;
        return mid;
    }
}
