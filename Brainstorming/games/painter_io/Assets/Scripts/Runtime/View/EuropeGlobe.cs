// Geometry of the globe of the Pays screen (docs/europe/GLOBE.md): the catalog's projected coordinates back to latitude
// and longitude, and latitude and longitude onto the sphere. Pure math, no Unity object, safe on a worker thread.
//
// The catalog (Resources/Europe/countries.json, tools/generate_europe.py project_xy) stores km in EPSG:3035 (ETRS89 LAEA
// Europe) relative to the origin (4321000, 3000000) m. EPSG:3035 is the ellipsoidal Lambert azimuthal equal-area
// projection (EPSG method 9820) on GRS80, latitude of origin 52 N, longitude of origin 10 E, false easting 4321000 m and
// false northing 3210000 m. CatalogToGeo is its exact inverse (Snyder, "Map Projections: A Working Manual", p. 187-190,
// and EPSG Guidance Note 7-2: authalic latitude, then the series back to the geodetic latitude), GeoToCatalog its forward.
// The world land (WorldLand) is given in geographic degrees, so both line up on the globe.
//
// The globe is a plain sphere of the Earth's mean radius (display only): a geodetic latitude and longitude are mapped
// straight onto it. Axes (the globe's local space, centred on the sphere): +Y is the north pole, the meridian 0 crosses
// the equator at -Z and the meridian 90 E at +X, so a camera outside the sphere sees east on its right with north up.
using System;
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class EuropeGlobe
    {
        /// <summary>Mean Earth radius (km): the globe's radius before the km-to-map-unit scale.</summary>
        public const double EarthRadiusKm = 6371.0;

        // GRS80 and EPSG:3035.
        private const double SemiMajorAxis = 6378137.0;
        private const double Flattening = 1.0 / 298.257222101;
        private const double OriginLatitude = 52.0, OriginLongitude = 10.0;
        private const double FalseEasting = 4321000.0, FalseNorthing = 3210000.0;
        // The catalog's origin (tools/generate_europe.py ORIGIN), in metres of EPSG:3035.
        private const double CatalogOriginEast = 4321000.0, CatalogOriginNorth = 3000000.0;
        private const double Deg = Math.PI / 180.0;

        private static readonly double E2, E, Qp, Rq, D, SinBeta0, CosBeta0, Series2, Series4, Series6;

        static EuropeGlobe()
        {
            E2 = Flattening * (2.0 - Flattening);
            E = Math.Sqrt(E2);
            Qp = Q(1.0);
            double phi0 = OriginLatitude * Deg;
            double beta0 = Math.Asin(Q(Math.Sin(phi0)) / Qp);
            SinBeta0 = Math.Sin(beta0);
            CosBeta0 = Math.Cos(beta0);
            Rq = SemiMajorAxis * Math.Sqrt(Qp / 2.0);
            double s0 = Math.Sin(phi0);
            D = SemiMajorAxis * (Math.Cos(phi0) / Math.Sqrt(1.0 - E2 * s0 * s0)) / (Rq * CosBeta0);
            double e4 = E2 * E2, e6 = e4 * E2;
            Series2 = E2 / 3.0 + 31.0 * e4 / 180.0 + 517.0 * e6 / 5040.0;
            Series4 = 23.0 * e4 / 360.0 + 251.0 * e6 / 3780.0;
            Series6 = 761.0 * e6 / 45360.0;
        }

        /// <summary>Snyder's q for sin(latitude) (eq. 3-12).</summary>
        private static double Q(double sinPhi)
        {
            double es = E * sinPhi;
            return (1.0 - E2) * (sinPhi / (1.0 - E2 * sinPhi * sinPhi) - 1.0 / (2.0 * E) * Math.Log((1.0 - es) / (1.0 + es)));
        }

        /// <summary>A catalog point (km, EPSG:3035 relative to the catalog origin) to geodetic degrees (exact inverse).</summary>
        public static void CatalogToGeo(double xKm, double yKm, out double latitude, out double longitude)
        {
            double x = CatalogOriginEast + xKm * 1000.0 - FalseEasting;
            double y = CatalogOriginNorth + yKm * 1000.0 - FalseNorthing;
            double rho = Math.Sqrt((x / D) * (x / D) + (D * y) * (D * y));
            if (rho < 1e-6)
            {
                latitude = OriginLatitude;
                longitude = OriginLongitude;
                return;
            }
            double c = 2.0 * Math.Asin(Math.Min(1.0, rho / (2.0 * Rq)));
            double sinC = Math.Sin(c), cosC = Math.Cos(c);
            double beta = Math.Asin(Math.Max(-1.0, Math.Min(1.0, cosC * SinBeta0 + D * y * sinC * CosBeta0 / rho)));
            double lambda = Math.Atan2(x * sinC, D * rho * CosBeta0 * cosC - D * D * y * SinBeta0 * sinC);
            double phi = beta + Series2 * Math.Sin(2.0 * beta) + Series4 * Math.Sin(4.0 * beta) + Series6 * Math.Sin(6.0 * beta);
            latitude = phi / Deg;
            longitude = WrapLongitude(OriginLongitude + lambda / Deg);
        }

        /// <summary>Geodetic degrees to a catalog point (km, EPSG:3035 relative to the catalog origin): the forward projection.</summary>
        public static void GeoToCatalog(double latitude, double longitude, out double xKm, out double yKm)
        {
            double phi = latitude * Deg;
            double dLambda = (longitude - OriginLongitude) * Deg;
            double beta = Math.Asin(Math.Max(-1.0, Math.Min(1.0, Q(Math.Sin(phi)) / Qp)));
            double sinBeta = Math.Sin(beta), cosBeta = Math.Cos(beta);
            double denominator = 1.0 + SinBeta0 * sinBeta + CosBeta0 * cosBeta * Math.Cos(dLambda);
            double b = Rq * Math.Sqrt(2.0 / Math.Max(denominator, 1e-12));   // the antipode of the origin has no image
            double east = FalseEasting + b * D * cosBeta * Math.Sin(dLambda);
            double north = FalseNorthing + (b / D) * (CosBeta0 * sinBeta - SinBeta0 * cosBeta * Math.Cos(dLambda));
            xKm = (east - CatalogOriginEast) / 1000.0;
            yKm = (north - CatalogOriginNorth) / 1000.0;
        }

        public static double WrapLongitude(double longitude)
        {
            longitude %= 360.0;
            if (longitude >= 180.0) longitude -= 360.0;
            else if (longitude < -180.0) longitude += 360.0;
            return longitude;
        }

        /// <summary>The unit vector of a latitude and longitude (degrees) in the globe's local space.</summary>
        public static Vector3 Direction(double latitude, double longitude)
        {
            double phi = latitude * Deg, lambda = longitude * Deg;
            double cosPhi = Math.Cos(phi);
            return new Vector3((float)(cosPhi * Math.Sin(lambda)), (float)Math.Sin(phi), (float)(-cosPhi * Math.Cos(lambda)));
        }

        /// <summary>The unit vector of a catalog point (km).</summary>
        public static Vector3 CatalogDirection(double xKm, double yKm)
        {
            CatalogToGeo(xKm, yKm, out double latitude, out double longitude);
            return Direction(latitude, longitude);
        }

        /// <summary>Latitude and longitude (degrees) of a direction of the globe's local space (any length but zero).</summary>
        public static void ToGeo(Vector3 direction, out double latitude, out double longitude)
        {
            double x = direction.x, y = direction.y, z = direction.z;
            double horizontal = Math.Sqrt(x * x + z * z);
            latitude = Math.Atan2(y, horizontal) / Deg;
            longitude = horizontal < 1e-12 ? 0.0 : Math.Atan2(x, -z) / Deg;
        }

        /// <summary>The local east (unit, tangent) at a longitude.</summary>
        public static Vector3 East(double longitude)
        {
            double lambda = longitude * Deg;
            return new Vector3((float)Math.Cos(lambda), 0f, (float)Math.Sin(lambda));
        }

        /// <summary>The local north (unit, tangent) at a latitude and longitude.</summary>
        public static Vector3 North(double latitude, double longitude)
        {
            double phi = latitude * Deg, lambda = longitude * Deg;
            double sinPhi = Math.Sin(phi);
            return new Vector3((float)(-sinPhi * Math.Sin(lambda)), (float)Math.Cos(phi), (float)(sinPhi * Math.Cos(lambda)));
        }

        /// <summary>
        /// The rotation of an ornament standing at this direction: local up along the surface normal, local forward toward
        /// the north (the flags lean back toward a camera that looks north, as on the flat map).
        /// </summary>
        public static Quaternion StandingRotation(Vector3 direction)
        {
            ToGeo(direction, out double latitude, out double longitude);
            return Quaternion.LookRotation(North(latitude, longitude), direction.normalized);
        }
    }
}
