namespace MobileShop.Models.Entities.Configuration;

public class ConnectorConfiguration : IEntityTypeConfiguration<Connector>
{
    public void Configure(EntityTypeBuilder<Connector> builder)
    {
        // unique, but only among live records - otherwise a soft-deleted connector would lock its name forever
        builder.HasIndex(c => c.Name)
            .IsUnique()
            .HasFilter("IsDeleted = 0"); /* SQLite */
    }
}
