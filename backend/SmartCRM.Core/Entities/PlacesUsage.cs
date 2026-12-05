namespace SmartCRM.Core.Entities;

/// <summary>
/// Google Places requests made on one day (UTC). The CRM's own guard on top of the quota set in Google Cloud,
/// so a search never runs past the free monthly allowance.
/// </summary>
public class PlacesUsage
{
    public DateOnly Day { get; set; }
    public int Requests { get; set; }
}
