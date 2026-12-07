namespace MobileShop.Models.Entities.Configuration;

public class CameraLensProtectorModelFitConfiguration : IEntityTypeConfiguration<CameraLensProtectorModelFit>
{
    public void Configure(EntityTypeBuilder<CameraLensProtectorModelFit> builder)
    {
        // unique, but only among live records - otherwise a soft-deleted link would block re-linking
        builder.HasIndex(f => new { f.CameraLensProtectorId, f.ModelId })
            .IsUnique()
            .HasFilter("IsDeleted = 0"); /* SQLite */

        builder.HasOne(f => f.CameraLensProtectorNavigation)
            .WithMany(c => c.ModelFits)
            .HasForeignKey(f => f.CameraLensProtectorId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(f => f.ModelNavigation)
            .WithMany(model => model.CameraLensProtectorFits)
            .HasForeignKey(f => f.ModelId)
            .OnDelete(DeleteBehavior.NoAction);
    }
}
