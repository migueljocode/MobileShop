namespace MobileShop.Models.Enums;

/// <summary>Temporary bridge between the stored <see cref="CableConnector"/> enum and connector Ids. Deleted in Step 4.1.</summary>
public static class LegacyConnector
{
    public static int ToId(CableConnector connector) => (int)connector + 1;

    public static bool TryFromId(int id, out CableConnector connector)
    {
        connector = (CableConnector)(id - 1);
        return Enum.IsDefined(connector);   // true exactly for Ids 1 to 9
    }
}
