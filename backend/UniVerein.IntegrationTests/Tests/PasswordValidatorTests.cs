using Shouldly;
using UniVerein.Api.Security;
using Xunit;

namespace UniVerein.IntegrationTests.Tests;

public class PasswordValidatorTests
{
    [Theory]
    [InlineData("Valid-Password-1")]
    [InlineData("Abcdefghij1!")]
    [InlineData("Passwort mit Leerzeichen 1")]
    [InlineData("Größe-Ändern-Üben-9")]
    public void IsValid_WithAllRequirements_ReturnsTrue(string password)
    {
        UniVereinPasswordValidator.IsValid(password).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Short-Pw-1!")]
    [InlineData("alllowercase-1!")]
    [InlineData("ALLUPPERCASE-1!")]
    [InlineData("No-Digits-Here-!")]
    [InlineData("NoSpecial1Chars")]
    [InlineData("123456789012")]
    public void IsValid_WithMissingRequirement_ReturnsFalse(string? password)
    {
        UniVereinPasswordValidator.IsValid(password).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_AtTheLengthLimits_AcceptsOnlyTheAllowedRange()
    {
        const string tail = "aA1!";

        UniVereinPasswordValidator.IsValid(tail + new string('x', UniVereinPasswordValidator.MinLength - tail.Length - 1)).ShouldBeFalse();
        UniVereinPasswordValidator.IsValid(tail + new string('x', UniVereinPasswordValidator.MinLength - tail.Length)).ShouldBeTrue();
        UniVereinPasswordValidator.IsValid(tail + new string('x', UniVereinPasswordValidator.MaxLength - tail.Length)).ShouldBeTrue();
        UniVereinPasswordValidator.IsValid(tail + new string('x', UniVereinPasswordValidator.MaxLength - tail.Length + 1)).ShouldBeFalse();
    }
}
