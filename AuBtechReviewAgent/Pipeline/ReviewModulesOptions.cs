using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Configuration;

namespace AuBtechReviewAgent;

// The "ReviewModules" settings: the keys of modules, or of single cards, that are shown as a preview while they are being
// built, such as ["multivocal", "rapid"]. A card key is needed when its module is already live: the systematic module runs
// today, and its rapid card is built behind it (decision 0021). A module in preview has its pages and a "Preview" chip on its cards although the cards still say
// "coming soon", so it can be developed and tried in Development without anyone seeing it in production. The setting is
// ignored outside Development, so a stray value on the server cannot open an unfinished module.
//
// A module's pages open when one of its cards is available or it is in preview. The site describes a card's review (on
// the model card, the privacy page and the like) on the same terms, so a review being built is described in Development
// and stays out of sight in production until its card is switched on (ReviewMethod.Available), which is the one switch
// that makes it public everywhere.
public sealed class ReviewModulesOptions
{
    public List<string> Preview { get; set; } = new();

    public bool IsPreview(string moduleKey) => Preview.Any(k => k.Equals(moduleKey, StringComparison.OrdinalIgnoreCase));

    public bool CanOpen(IReviewModule module) => module.Cards.Any(c => c.Available) || IsPreview(module.Key);

    public bool IsPreview(ReviewMethod card) => IsPreview(card.Key) || IsPreview(ReviewModules.ForCard(card.Key).Key);

    public bool Opens(ReviewMethod card) => card.Available || IsPreview(card);

    public bool Shows(string cardKey)
    {
        var module = ReviewModules.ForCard(cardKey);
        var card = module.Cards.FirstOrDefault(c => c.Key.Equals(cardKey, StringComparison.OrdinalIgnoreCase));
        return card != null && Opens(card);
    }

    public static ReviewModulesOptions From(IConfiguration configuration, bool isDevelopment)
    {
        var options = configuration.GetSection("ReviewModules").Get<ReviewModulesOptions>() ?? new ReviewModulesOptions();
        if (!isDevelopment) options.Preview.Clear();
        return options;
    }
}
