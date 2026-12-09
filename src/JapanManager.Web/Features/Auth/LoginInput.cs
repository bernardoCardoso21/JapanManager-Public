using System.ComponentModel.DataAnnotations;

namespace JapanManager.Web.Features.Auth;

public sealed class LoginInput
{
    [Required(ErrorMessage = "Enter your user name.")]
    public string UserName { get; set; } = "";

    [Required(ErrorMessage = "Enter your password.")]
    public string Password { get; set; } = "";
}
