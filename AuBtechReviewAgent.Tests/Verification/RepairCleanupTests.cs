using AuBtechReviewAgent;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The spacing and punctuation left behind when a citation marker is removed (issue #783): the space before the marker
/// goes with it, no space is left before a closing mark, and a marker that keeps a reference keeps its own spacing.
/// </summary>
public class RepairCleanupTests
{
    [Theory]
    [InlineData("Loops recover [1].", 1, "Loops recover.")]
    [InlineData("Loops recover [1]; they fail [2].", 1, "Loops recover; they fail [2].")]
    [InlineData("Loops recover [1]: they fail.", 1, "Loops recover: they fail.")]
    [InlineData("Do loops recover [1]?", 1, "Do loops recover?")]
    [InlineData("Loops recover [1]!", 1, "Loops recover!")]
    [InlineData("Loops recover from faults [1], and fail [2].", 1, "Loops recover from faults, and fail [2].")]
    [InlineData("Loops [1] recover.", 1, "Loops recover.")]
    [InlineData("Loops recover\n[1].", 1, "Loops recover.")]
    [InlineData("It was studied by [1] [2].", 1, "It was studied by [2].")]
    [InlineData("Loops recover [1] [2].", 2, "Loops recover [1].")]
    public void ARemovedMarkerTakesItsLeadingSpaceAndLeavesNoSpaceBeforePunctuation(string sentence, int reference, string expected) =>
        Assert.Equal(expected, CitationRepairer.RemoveReference(sentence, reference));

    [Theory]
    [InlineData("Loops recover [1, 2, 3].", 2, "Loops recover [1, 3].")]
    [InlineData("Loops recover[1, 2].", 2, "Loops recover[1].")]
    [InlineData("Loops recover [2-4].", 3, "Loops recover [2, 4].")]
    [InlineData("Loops recover [3].", 1, "Loops recover [3].")]
    public void AMarkerThatKeepsAReferenceKeepsItsOwnSpacing(string sentence, int reference, string expected) =>
        Assert.Equal(expected, CitationRepairer.RemoveReference(sentence, reference));
}
