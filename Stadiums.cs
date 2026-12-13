using System.Collections.Generic;

class Stadium
{
    public double Lat, Lon; public bool Dome;
    public Stadium(double lat, double lon, bool dome) { Lat = lat; Lon = lon; Dome = dome; }
}

// ESPN team abbreviation -> home stadium. Coordinates are approximate.
// shortcut: retractable and canopy roofs (ARI ATL DAL HOU IND LAR LAC) count as domes; upgrade if roof-open games matter.
static class Stadiums
{
    public static readonly Dictionary<string, Stadium> All = new Dictionary<string, Stadium>
    {
        { "ARI", new Stadium(33.528, -112.263, true) }, { "ATL", new Stadium(33.755, -84.401, true) },
        { "BAL", new Stadium(39.278, -76.623, false) }, { "BUF", new Stadium(42.774, -78.787, false) },
        { "CAR", new Stadium(35.226, -80.853, false) }, { "CHI", new Stadium(41.862, -87.617, false) },
        { "CIN", new Stadium(39.095, -84.516, false) }, { "CLE", new Stadium(41.506, -81.700, false) },
        { "DAL", new Stadium(32.748, -97.093, true) }, { "DEN", new Stadium(39.744, -105.020, false) },
        { "DET", new Stadium(42.340, -83.046, true) }, { "GB", new Stadium(44.501, -88.062, false) },
        { "HOU", new Stadium(29.685, -95.411, true) }, { "IND", new Stadium(39.760, -86.164, true) },
        { "JAX", new Stadium(30.324, -81.637, false) }, { "KC", new Stadium(39.049, -94.484, false) },
        { "LAC", new Stadium(33.953, -118.339, true) }, { "LAR", new Stadium(33.953, -118.339, true) },
        { "LV", new Stadium(36.091, -115.184, true) }, { "MIA", new Stadium(25.958, -80.239, false) },
        { "MIN", new Stadium(44.974, -93.258, true) }, { "NE", new Stadium(42.091, -71.264, false) },
        { "NO", new Stadium(29.951, -90.081, true) }, { "NYG", new Stadium(40.814, -74.074, false) },
        { "NYJ", new Stadium(40.814, -74.074, false) }, { "PHI", new Stadium(39.901, -75.167, false) },
        { "PIT", new Stadium(40.447, -80.016, false) }, { "SEA", new Stadium(47.595, -122.332, false) },
        { "SF", new Stadium(37.403, -121.970, false) }, { "TB", new Stadium(27.976, -82.503, false) },
        { "TEN", new Stadium(36.166, -86.771, false) }, { "WSH", new Stadium(38.908, -76.864, false) }
    };
}
