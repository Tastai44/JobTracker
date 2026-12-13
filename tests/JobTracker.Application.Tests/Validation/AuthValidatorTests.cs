using JobTracker.Application.Auth;

namespace JobTracker.Application.Tests.Validation;

public class AuthValidatorTests
{
    private readonly RegisterRequestValidator _register = new();
    private readonly LoginRequestValidator _login = new();

    [Fact]
    public void Register_ValidRequest_Passes()
    {
        Assert.True(_register.Validate(new RegisterRequest("sam@example.com", "Passw0rdX")).IsValid);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-email")]
    public void Register_InvalidEmail_Fails(string email)
    {
        var result = _register.Validate(new RegisterRequest(email, "Passw0rdX"));

        Assert.Contains(result.Errors, e => e.PropertyName == "Email");
    }

    [Fact]
    public void Register_TooLongEmail_Fails()
    {
        var email = new string('a', AuthRules.EmailMaxLength) + "@example.com";

        Assert.Contains(_register.Validate(new RegisterRequest(email, "Passw0rdX")).Errors, e => e.PropertyName == "Email");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Short1")]
    public void Register_ShortPassword_Fails(string password)
    {
        var result = _register.Validate(new RegisterRequest("sam@example.com", password));

        Assert.Contains(result.Errors, e => e.PropertyName == "Password");
    }

    [Fact]
    public void Register_TooLongPassword_Fails()
    {
        var password = "Aa1" + new string('x', AuthRules.PasswordMaxLength);

        Assert.Contains(_register.Validate(new RegisterRequest("sam@example.com", password)).Errors, e => e.PropertyName == "Password");
    }

    [Fact]
    public void Login_MissingFields_Fail()
    {
        var result = _login.Validate(new LoginRequest("", ""));

        Assert.Contains(result.Errors, e => e.PropertyName == "Email");
        Assert.Contains(result.Errors, e => e.PropertyName == "Password");
    }

    [Fact]
    public void Login_DoesNotApplyPasswordRules()
    {
        // Login only checks the shape, so a wrong password gets the same 401 whatever it looks like.
        Assert.True(_login.Validate(new LoginRequest("sam@example.com", "x")).IsValid);
    }
}
