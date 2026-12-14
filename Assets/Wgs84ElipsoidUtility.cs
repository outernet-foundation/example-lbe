using System;

public class Wgs84ElipsoidUtility
{
    // WGS 84 ellipsoid parameters (meters)
    private const double Wgs84SemiMajorAxis = 6378137.0;
    private const double Wgs84Flattening = 1.0 / 298.257223563;

    private const double Wgs84EccentricitySquared =
        Wgs84Flattening * (2.0 - Wgs84Flattening);

    private const double Wgs84SemiMinorAxis =
        Wgs84SemiMajorAxis * (1.0 - Wgs84Flattening);

    private const double Wgs84SecondEccentricitySquared =
        (Wgs84SemiMajorAxis * Wgs84SemiMajorAxis -
         Wgs84SemiMinorAxis * Wgs84SemiMinorAxis) /
        (Wgs84SemiMinorAxis * Wgs84SemiMinorAxis);


    public static (double Latitude, double Longitude, double Height) EcefToLatLonHeight(double x, double y, double z)
    {
        double a = Wgs84SemiMajorAxis;
        double b = Wgs84SemiMinorAxis;
        double e2 = Wgs84EccentricitySquared;
        double ep2 = Wgs84SecondEccentricitySquared;

        double p = Math.Sqrt(x * x + y * y);

        double longitude = Math.Atan2(y, x);

        double theta = Math.Atan2(z * a, p * b);

        double sinTheta = Math.Sin(theta);
        double cosTheta = Math.Cos(theta);

        double latitude = Math.Atan2(
            z + ep2 * b * sinTheta * sinTheta * sinTheta,
            p - e2 * a * cosTheta * cosTheta * cosTheta);

        double sinLatitude = Math.Sin(latitude);

        double height =
            p * Math.Cos(latitude) +
            z * sinLatitude -
            a * Math.Sqrt(1.0 - e2 * sinLatitude * sinLatitude);

        return (
            Latitude: latitude * (180.0 / Math.PI),
            Longitude: longitude * (180.0 / Math.PI),
            Height: height
        );
    }
}
