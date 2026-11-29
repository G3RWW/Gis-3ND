# GeoSpėk – mini GeoGuessr su ArcGIS Maps SDK for Unity

3 darbas: Darbas su papildyta (virtualia) realybe (iki 2026-12-09).

Jus „numeta" į atsitiktinę vietą ant 3D Žemės rutulio (palydovinės nuotraukos + reljefas + OSM 3D pastatai).
Apsidairykite, tada pakilkite į kosmosą ir spustelėkite ant gaublio vietą, kur, jūsų manymu, buvote.
Taškai skaičiuojami pagal atstumą: `5000 · e^(−atstumas_km / 2000)`, 5 raundai.

## Paleidimas

1. Atidarykite projektą su **Unity 6000.3.6f1** (Unity Hub).
2. Įdiekite **ArcGIS Maps SDK for Unity**: atsisiųskite `.tgz` iš
   <https://developers.arcgis.com/unity/> (reikia nemokamos ArcGIS paskyros), tada
   *Window → Package Manager → + → Install package from tarball…*.
   Kol paketas neįdiegtas, `Assets/Scripts` nesikompiliuos – tai normalu.
3. Susikurkite API raktą (<https://location.arcgis.com/> → Developer credentials) su
   teisėmis *Basemaps* ir *Elevation*.
4. Sukurkite failą `Assets/Resources/ArcGISApiKey.txt` ir įklijuokite raktą (failas yra `.gitignore`).
   Arba scenoje pridėkite `GeoGuessGame` komponentą ir raktą įrašykite į *API Key* lauką.
5. Atidarykite `Assets/Scenes/SampleScene` ir spauskite **Play**. Žaidimo objektas sukuriamas automatiškai.

## Valdymas

| Etapas | Veiksmas |
|---|---|
| Apsidairymas | tempti pele – sukti vaizdą, ratukas – priartinti, **Space** – spėti |
| Spėjimas | tempti – sukti gaublį, ratukas – artinti, spustelėti – padėti žymeklį, **Enter** – patvirtinti |
| Rezultatas | mėlyna – spėjimas, raudona – tikra vieta, **Space** – kitas raundas |

## Struktūra

- `Assets/Scripts/GeoGuessGame.cs` – visa žaidimo logika: žemėlapio (Global scene) kūrimas iš kodo,
  kamera (`ArcGISCameraComponent`, `ArcGISLocationComponent`, `ArcGISCameraControllerComponent`),
  spustelėjimas ant gaublio (`MeshCollidersEnabled` + `Physics.Raycast` + `EngineToGeographic`),
  atstumas (Haversine), IMGUI sąsaja.
- `Assets/Scripts/GeoLocations.cs` – vietų sąrašas (įskaitant Vilnių, Kuršių neriją, Kauną). Lengva papildyti.

Naudojami ArcGIS sluoksniai: *ArcGIS Imagery* basemap, *World Elevation 3D*, *OpenStreetMap 3D Buildings*.
