namespace MobileShop.Models.Entities;

[Table("Connectors")]
public class Connector : BaseEntity
{
    [Required, StringLength(100)]
    public string Name { get; set; } = string.Empty;
}
