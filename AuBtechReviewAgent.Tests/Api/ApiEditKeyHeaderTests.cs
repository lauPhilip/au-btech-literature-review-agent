using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Xunit;

namespace AuBtechReviewAgent.Tests;

/// <summary>
/// The fuzz property of #817 found that a cancel with two blank X-Edit-Key lines (" " and "") was answered 401 or 403
/// depending on whether the empty line reached the server. Blank copies of the header are now left out.
/// </summary>
public class ApiEditKeyHeaderTests
{
    private static HttpRequest With(params string[] values)
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[ApiEndpoints.EditKeyHeader] = new StringValues(values);
        return context.Request;
    }

    [Fact]
    public void Blank_copies_of_the_header_count_as_no_key()
    {
        Assert.Equal("", ApiEndpoints.EditKeyFrom(With(" ", "")));
        Assert.Equal("", ApiEndpoints.EditKeyFrom(With()));
    }

    [Fact]
    public void A_key_is_trimmed_and_blank_copies_beside_it_are_dropped()
    {
        Assert.Equal("abc", ApiEndpoints.EditKeyFrom(With(" abc ", "")));
        Assert.Equal("abc,def", ApiEndpoints.EditKeyFrom(With("abc", " ", "def")));
    }
}
