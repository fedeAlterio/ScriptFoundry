namespace System;

public static class ArgumentScalingExtensions
{
    public static double Scaled(this double value, double factor = 2)
    {
        return value * factor;
    }
}
