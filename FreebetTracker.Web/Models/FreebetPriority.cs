using System.ComponentModel.DataAnnotations;

namespace FreebetTracker.Web.Models;

public enum FreebetPriority
{
    [Display(Name = "Normal")]
    Normal = 0,

    [Display(Name = "Høj")]
    High = 1
}
