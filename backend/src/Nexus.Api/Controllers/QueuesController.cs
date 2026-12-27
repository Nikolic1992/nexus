using Microsoft.AspNetCore.Mvc;
using Nexus.Api.Authorization;
using Nexus.Application.Features.Tickets;
using Nexus.Application.Identity;

namespace Nexus.Api.Controllers;

[ApiController]
[Route("api/v1/queues")]
[HasPermission(Permissions.TicketsRead)]
public sealed class QueuesController : ControllerBase
{
    /// <summary>Lists the queues of the departments the caller works in, with what waits in each.</summary>
    /// <remarks>Empty for people who do not handle tickets. GET /tickets lists the contents of a queue.</remarks>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TicketQueue>>(StatusCodes.Status200OK)]
    public Task<IReadOnlyList<TicketQueue>> List(
        [FromServices] ListQueuesHandler handler, CancellationToken cancellationToken) =>
        handler.HandleAsync(User.GetUserId(), cancellationToken);
}
