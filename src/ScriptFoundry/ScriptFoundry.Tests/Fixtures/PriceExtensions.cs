namespace ScriptFoundry.Tests.Extensions;

public static class PriceExtensions
{
    public static double WithVat(this double price, double rate)
    {
        return price * (1 + rate);
    }

    public static double Halved(this double price)
    {
        return price / 2;
    }
}

public static class OtherPriceExtensions
{
    public static double WithVat(this double price, double rate)
    {
        return price;
    }
}

public static class NotAnExtensionClass
{
    public static double Twice(double value)
    {
        return value * 2;
    }
}
