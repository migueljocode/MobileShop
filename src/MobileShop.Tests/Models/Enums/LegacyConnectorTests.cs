namespace MobileShop.Tests.Models.Enums;

public class LegacyConnectorTests
{
    [Fact]
    public void ToId_and_TryFromId_round_trip_all_nine_connectors()
    {
        var expected = new (CableConnector EnumValue, string FriendlyName)[]
        {
            (CableConnector.UsbC, "USB-C"),
            (CableConnector.UsbA, "USB-A"),
            (CableConnector.Lightning, "Lightning"),
            (CableConnector.MicroUsb, "Micro-USB"),
            (CableConnector.UsbMini, "Mini-USB"),
            (CableConnector.UsbB, "USB-B"),
            (CableConnector.Hdmi, "HDMI"),
            (CableConnector.Jack35, "3.5 mm jack"),
            (CableConnector.Other, "Other"),
        };

        Assert.Equal(Enum.GetValues<CableConnector>().Length, expected.Length);

        foreach (var (enumValue, friendlyName) in expected)
        {
            var id = LegacyConnector.ToId(enumValue);
            Assert.True(LegacyConnector.TryFromId(id, out var roundTripped));
            Assert.Equal(enumValue, roundTripped);

            var testDataRow = Assert.Single(ConnectorTestData.All, row => row.Name == friendlyName);
            Assert.Equal(testDataRow.Id, id);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(-1)]
    public void TryFromId_rejects_out_of_range_ids(int id)
    {
        Assert.False(LegacyConnector.TryFromId(id, out _));
    }
}
