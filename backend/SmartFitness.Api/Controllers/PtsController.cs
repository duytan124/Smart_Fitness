using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartFitness.Core.DTOs.Profiles;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Api.Controllers;

[ApiController]
[Route("api/v1/pts")]
[Authorize]
public sealed class PtsController(IStaffPtService staffPtService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PublicPtDto>>> ListPublicPts(CancellationToken ct)
    {
        var result = await staffPtService.ListPublicPtsAsync(ct);
        return Ok(result);
    }
}
