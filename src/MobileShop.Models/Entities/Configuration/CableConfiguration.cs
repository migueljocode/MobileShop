namespace MobileShop.Models.Entities.Configuration;

public class CableConfiguration : IEntityTypeConfiguration<Cable>
{
    public void Configure(EntityTypeBuilder<Cable> builder)
    {
        builder.HasOne(c => c.ProductNavigation)
            .WithOne(product => product.CableProfile)
            .HasForeignKey<Cable>(c => c.ProductId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(c => c.Connector1Navigation)
            .WithMany()
            .HasForeignKey(c => c.Connector1Id)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(c => c.Connector2Navigation)
            .WithMany()
            .HasForeignKey(c => c.Connector2Id)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
