using Microsoft.AspNetCore.Http;
using PxWebAiSearch.Api.Endpoints.PxWeb;

namespace PxWebAiSearch.Tests;

[TestClass]
public sealed class TestRoutesTests
{
    [TestMethod]
    public async Task A_request_through_PxWebs_test_route_is_refused_while_they_are_off()
    {
        var (passed, status) = await Send(enabled: false, throughTestRoute: true);

        Assert.IsFalse(passed);
        Assert.AreEqual(StatusCodes.Status404NotFound, status);
    }

    [TestMethod]
    public async Task A_request_through_PxWebs_test_route_gets_through_when_they_are_on()
    {
        var (passed, _) = await Send(enabled: true, throughTestRoute: true);

        Assert.IsTrue(passed);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task A_request_from_inside_the_stack_always_gets_through(bool enabled)
    {
        var (passed, _) = await Send(enabled, throughTestRoute: false);

        Assert.IsTrue(passed);
    }

    private static async Task<(bool Passed, int Status)> Send(bool enabled, bool throughTestRoute)
    {
        var passed = false;
        var context = new DefaultHttpContext();
        if (throughTestRoute)
            context.Request.Headers[TestRoutes.Header] = "1";
        await new TestRoutes(_ => { passed = true; return Task.CompletedTask; }, enabled).InvokeAsync(context);
        return (passed, context.Response.StatusCode);
    }
}
