namespace MobileShop.Models.Entities.Configuration;

public class CameraLensProtectorConfiguration : IEntityTypeConfiguration<CameraLensProtector>
{
    public void Configure(EntityTypeBuilder<CameraLensProtector> builder)
    {
        builder.HasOne(c => c.ProductNavigation)
            .WithOne(product => product.CameraLensProtectorProfile)
            .HasForeignKey<CameraLensProtector>(c => c.ProductId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
