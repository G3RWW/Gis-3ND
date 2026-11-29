using System;

/// <summary>
/// One place the player can be dropped into.
/// Altitude is metres above sea level (WGS84 ellipsoid height, approx.), chosen
/// a little above the local ground so the camera does not start underground.
/// </summary>
[Serializable]
public struct GeoLocation
{
    public string Name;
    public double Longitude;
    public double Latitude;
    public double Altitude;
    public double Heading;

    public GeoLocation(string name, double lon, double lat, double alt, double heading)
    {
        Name = name;
        Longitude = lon;
        Latitude = lat;
        Altitude = alt;
        Heading = heading;
    }
}

public static class GeoLocations
{
    // Places that look recognisable from imagery + terrain + 3D buildings.
    public static readonly GeoLocation[] All =
    {
        new GeoLocation("Vilnius, Lietuva (Gedimino pilis)", 25.2908, 54.6867, 420, 250),
        new GeoLocation("Kuršių nerija, Lietuva (Parnidžio kopa)", 21.0060, 55.2920, 260, 200),
        new GeoLocation("Kaunas, Lietuva (santaka)", 23.8890, 54.8985, 330, 90),
        new GeoLocation("Riga, Latvija", 24.1052, 56.9496, 300, 0),
        new GeoLocation("Paris, France", 2.2945, 48.8584, 450, 120),
        new GeoLocation("New York, USA", -74.0110, 40.7060, 500, 30),
        new GeoLocation("Grand Canyon, USA", -112.1129, 36.0580, 2600, 0),
        new GeoLocation("Rio de Janeiro, Brazil", -43.1570, -22.9490, 450, 280),
        new GeoLocation("Matterhorn, Switzerland", 7.7200, 45.9600, 3800, 250),
        new GeoLocation("Mount Fuji, Japan", 138.7000, 35.3000, 4600, 0),
        new GeoLocation("Giza, Egypt", 31.1250, 29.9700, 450, 270),
        new GeoLocation("Sydney, Australia", 151.2140, -33.8530, 350, 120),
        new GeoLocation("Cape Town, South Africa", 18.4100, -33.9300, 1400, 180),
        new GeoLocation("Venice, Italy", 12.3380, 45.4340, 350, 90),
        new GeoLocation("Uluru, Australia", 131.0100, -25.3700, 900, 0),
        new GeoLocation("Reykjavik, Iceland", -21.9300, 64.1420, 300, 0),
        new GeoLocation("Dubai, UAE", 55.2700, 25.1900, 800, 340),
        new GeoLocation("Machu Picchu, Peru", -72.5450, -13.1630, 2900, 330),
    };
}
