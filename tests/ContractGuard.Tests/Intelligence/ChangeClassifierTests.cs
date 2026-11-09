using ContractGuard.Core.Models;
using ContractGuard.Engine.Intelligence;
using Xunit;

namespace ContractGuard.Tests.Intelligence;

public class ChangeClassifierTests
{
    private readonly ChangeClassifier _classifier = new();

    [Theory]
    [InlineData("PaymentMethodTypes is deprecated in favor of automatic payment methods", "", ChangeCategory.Deprecation)]
    [InlineData("Major release: breaking changes in chat completions API", "", ChangeCategory.BreakingChange)]
    [InlineData("Legacy WindowsAzure.Storage service retirement and EOL notice", "", ChangeCategory.ServiceRetirement)]
    [InlineData("Removed parameter 'messagingServiceSid' requirement for legacy campaigns", "", ChangeCategory.RequestParameterChanged)]
    [InlineData("Update OAuth 2.0 authentication credentials and token format", "", ChangeCategory.AuthenticationChange)]
    [InlineData("Migration guide for upgrading from v1.0 to v2.0", "", ChangeCategory.SdkVersionMigration)]
    [InlineData("Bug fix in connection pool timeout calculation", "", ChangeCategory.Informational)]
    public void ClassifyCategory_IdentifiesCorrectCategory(string title, string body, ChangeCategory expected)
    {
        var category = _classifier.ClassifyCategory(title, body);
        Assert.Equal(expected, category);
    }

    [Fact]
    public void ClassifySeverity_Critical_ForServiceRetirementOrMajorBreakingChange()
    {
        var sev1 = _classifier.ClassifySeverity(ChangeCategory.ServiceRetirement, "Service retirement", "End of life");
        Assert.Equal(ChangeSeverity.Critical, sev1);

        var sev2 = _classifier.ClassifySeverity(ChangeCategory.BreakingChange, "Major breaking rewrite", "All methods completely replaced");
        Assert.Equal(ChangeSeverity.Critical, sev2);
    }

    [Fact]
    public void ClassifySeverity_High_ForDeprecationAndEndpointRetired()
    {
        var sev1 = _classifier.ClassifySeverity(ChangeCategory.Deprecation, "Method deprecated", "Use successor");
        Assert.Equal(ChangeSeverity.High, sev1);

        var sev2 = _classifier.ClassifySeverity(ChangeCategory.EndpointRetired, "Endpoint retired", "Removed from router");
        Assert.Equal(ChangeSeverity.High, sev2);
    }

    [Fact]
    public void ExtractAffectedVersionRange_FromReleaseTag_ProducesUpperBoundedRange()
    {
        var range1 = _classifier.ExtractAffectedVersionRange("Release", "Notes", "v44.0.0");
        Assert.Equal("< 44.0.0", range1);

        var range2 = _classifier.ExtractAffectedVersionRange("Release", "Notes", "2.0.0");
        Assert.Equal("< 2.0.0", range2);
    }

    [Fact]
    public void ExtractAffectedVersionRange_FromTextBody_ExtractsPriorToPattern()
    {
        var range = _classifier.ExtractAffectedVersionRange("Update Notice", "Affects SDK versions prior to 12.0.0");
        Assert.Equal("< 12.0.0", range);
    }

    [Theory]
    [InlineData("stripe", "PaymentIntent service update with PaymentMethodTypes array", "PaymentIntentService.CreateAsync", "PaymentMethodTypes")]
    [InlineData("openai", "OpenAIClient GetChatCompletions is replaced by ChatClient", "OpenAIClient.GetChatCompletions", null)]
    [InlineData("twilio", "MessageResource create requires messagingServiceSid registration", "MessageResource.Create", "messagingServiceSid")]
    [InlineData("aws", "Amazon S3 PutObject path-style ForcePathStyle deprecation", "AmazonS3Client.PutObjectAsync", "ForcePathStyle")]
    [InlineData("azure", "CloudBlockBlob UploadFromStream is deprecated in v12", "CloudBlockBlob.UploadFromStreamAsync", null)]
    public void ExtractAffectedTargets_ExtractsExpectedSymbolAndField(string provider, string text, string? expectedSymbol, string? expectedField)
    {
        var (symbol, field, _) = _classifier.ExtractAffectedTargets(provider, text, "");
        Assert.Equal(expectedSymbol, symbol);
        Assert.Equal(expectedField, field);
    }
}
