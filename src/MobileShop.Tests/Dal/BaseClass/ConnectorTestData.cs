namespace MobileShop.Tests.Dal.BaseClass;

public static class ConnectorTestData
{
    public const int UsbC = 1, UsbA = 2, Lightning = 3, MicroUsb = 4, UsbMini = 5, UsbB = 6, Hdmi = 7, Jack35 = 8, Other = 9;

    public static readonly IReadOnlyList<(int Id, string Name)> All =
    [
        (UsbC, "USB-C"),
        (UsbA, "USB-A"),
        (Lightning, "Lightning"),
        (MicroUsb, "Micro-USB"),
        (UsbMini, "Mini-USB"),
        (UsbB, "USB-B"),
        (Hdmi, "HDMI"),
        (Jack35, "3.5 mm jack"),
        (Other, "Other")
    ];

    public static void Seed(AppDbContext context)
    {
        foreach (var (id, name) in All)
        {
            if (!context.Connectors.IgnoreQueryFilters().Any(c => c.Id == id))
            {
                context.Connectors.Add(new Connector { Id = id, Name = name });
            }
        }

        context.SaveChanges();
        context.ChangeTracker.Clear();
    }
}
