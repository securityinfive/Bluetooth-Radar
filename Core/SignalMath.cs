using System;

namespace BluetoothRadar.Core;

/// <summary>One-dimensional Kalman filter tuned for BLE RSSI noise.</summary>
public sealed class KalmanFilter
{
    private readonly double _q; // process noise: how fast the true signal can change
    private readonly double _r; // measurement noise: how jumpy single readings are
    private double _p = 1;
    private double? _x;

    public KalmanFilter(double processNoise = 0.5, double measurementNoise = 6.0)
    {
        _q = processNoise;
        _r = measurementNoise;
    }

    public double? Value => _x;

    public double Update(double measurement)
    {
        if (_x is null) { _x = measurement; return measurement; }
        _p += _q;
        double k = _p / (_p + _r);
        _x += k * (measurement - _x.Value);
        _p *= 1 - k;
        return _x.Value;
    }
}

public static class DistanceEstimator
{
    /// <summary>
    /// Log-distance path-loss model: d = 10 ^ ((P1m - RSSI) / (10 * n)).
    /// If the device advertises TX power (power at 0 m), P1m is approximated as TX - 41 dB.
    /// Accuracy is rough: about 1 to 3 m up close, much worse past 10 m or through walls.
    /// </summary>
    public static double Estimate(double rssi, short? txPower, double defaultAt1m, double n)
    {
        double p1m = txPower.HasValue && txPower.Value > -40 && txPower.Value < 25 ? txPower.Value - 41 : defaultAt1m;
        double d = Math.Pow(10, (p1m - rssi) / (10 * n));
        return Math.Clamp(d, 0.1, 100);
    }
}
