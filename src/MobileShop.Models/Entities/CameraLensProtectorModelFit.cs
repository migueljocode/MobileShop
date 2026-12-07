namespace MobileShop.Models.Entities;

/// <summary>
/// Explicit many-to-many join between <see cref="CameraLensProtector"/> and <see cref="Model"/>:
/// which phone models a given camera lens protector fits.
/// </summary>
[Table("CameraLensProtectorModelFits")]
public class CameraLensProtectorModelFit : BaseEntity
{
    public int CameraLensProtectorId { get; set; }
    public virtual CameraLensProtector CameraLensProtectorNavigation { get; set; } = null!;

    public int ModelId { get; set; }
    public virtual Model ModelNavigation { get; set; } = null!;
}
