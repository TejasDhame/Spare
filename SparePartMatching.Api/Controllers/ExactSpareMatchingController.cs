using Microsoft.AspNetCore.Mvc;
using SparePartMatching.Api.Models;
using SparePartMatching.Api.Services;

namespace SparePartMatching.Api.Controllers;

[ApiController]
[Route("api/spare-part-matching")]
public class ExactSpareMatchingController(
    IExactSpareJsonMatchingService exactSpareJsonMatchingService) : ControllerBase
{
    [HttpPost("exact-match")]
    public ActionResult<ExactSpareJsonMatchingResponse> MatchExact(
        [FromBody] List<ExactSpareJsonRequest> request)
    {
        if (request.Count == 0)
            return BadRequest(new { message = "At least one spare part is required." });

        var response = exactSpareJsonMatchingService.MatchExact(request);
        if (response.InventoryCount == 0)
            return BadRequest(new { message = "Inventory data is empty." });

        return Ok(response);
    }
}
