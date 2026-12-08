using System.Reflection;
using LexiLoop.Api.Controllers;
using LexiLoop.Application.Dictionary.Ai;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace LexiLoop.Api.Tests;

public sealed class DictionaryLazyEndpointTests
{
    [Theory]
    [InlineData("ready",200)][InlineData("partial",200)][InlineData("needs_review",200)]
    [InlineData("pending",202)][InlineData("not_found",404)][InlineData("invalid_input",400)][InlineData("unavailable",503)]
    public async Task FocusedStatusesPreserveTheirTypedScopeAndGetOnlyReads(string status,int expected)
    {
        var owner=Guid.NewGuid();var sense=Guid.NewGuid();var id=Guid.NewGuid();
        var service=new Details(new(status,owner,sense,"sense_details",null,id));
        var controller=new DictionaryDetailsController(service,null!,NullLogger<DictionaryDetailsController>.Instance);
        var command=new DictionaryDetailsRequest(owner,sense,"en","sense_details");
        var response=Assert.IsType<ObjectResult>((await controller.RequestDetails(command,default)).Result);
        Assert.Equal(expected,response.StatusCode);Assert.Same(command,service.Command);
        var read=Assert.IsType<ObjectResult>((await controller.Read(id,default)).Result);
        Assert.Equal(expected,read.StatusCode);Assert.Equal(1,service.Writes);Assert.Equal(1,service.Reads);
        Assert.Same(response.Value,read.Value);
    }

    [Fact]
    public void FocusedAndContinuationEndpointsRequireAuthentication()
    {
        Assert.NotNull(typeof(DictionaryDetailsController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.Equal("details",typeof(DictionaryDetailsController).GetMethod("RequestDetails")!.GetCustomAttribute<HttpPostAttribute>()!.Template);
        Assert.Equal("resolve/continue",typeof(DictionaryDetailsController).GetMethod("Continue")!.GetCustomAttribute<HttpPostAttribute>()!.Template);
        Assert.NotNull(typeof(DictionaryDetailsController).GetMethod("Read")!.GetCustomAttribute<HttpGetAttribute>());
    }
    private sealed class Details(DictionaryDetailsResult result):IDictionaryDetailsService
    {
        internal int Writes,Reads;internal DictionaryDetailsRequest? Command;
        public Task<DictionaryDetailsResult> RequestDetailsAsync(DictionaryDetailsRequest request,CancellationToken token){Writes++;Command=request;return Task.FromResult(result);}
        public Task<DictionaryDetailsResult> ReadDetailsAsync(Guid requestId,CancellationToken token){Reads++;return Task.FromResult(result);}
        public Task<DictionaryQueryStartResult> ContinueCoreAsync(DictionaryCoreContinuationRequest request,CancellationToken token)=>throw new InvalidOperationException("Unexpected continuation");
    }
}
