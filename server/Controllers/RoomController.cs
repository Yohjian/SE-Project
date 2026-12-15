using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using QuattroLingo.DTOs.Request;
using QuattroLingo.Extensions;
using QuattroLingo.Interfaces.Services;

namespace QuattroLingo.Controllers
{
    [ApiController]
    [Route("api/rooms")]
    public class RoomController(IRoomService roomService, IGameService gameService) : ControllerBase
    {
        [Authorize]
        [HttpPost]
        public async Task<IActionResult> CreateRoom(CreateRoom dto)
        {
            var result = await roomService.CreateRoomAsync(dto, User.GetUserId());

            return CreatedAtAction(
                nameof(GetByCode),
                new { code = result.JoinCode },
                result);
        }

        [HttpGet("public")]
        public async Task<IActionResult> GetPublicRooms()
        {
            var result = await roomService.GetPublicRoomAsync();

            return Ok(result);
        }

        [Authorize]
        [HttpGet("mine")]
        public async Task<IActionResult> GetMyRooms()
        {
            var result = await roomService.GetMyRoomsAsync(User.GetUserId());

            return Ok(result);
        }

        [EnableRateLimiting("room-lookup")]
        [HttpGet("{code}")]
        public async Task<IActionResult> GetByCode(string code)
        {
            var result = await roomService.GetByCodeAsync(code);
            return Ok(result);
        }

        [Authorize]
        [HttpPost("{code}/cancel")]
        public async Task<IActionResult> CancelRoom(string code)
        {
            await gameService.CancelRoomAsync(code, User.GetUserId());
            return NoContent();
        }

        [Authorize]
        [HttpPost("{code}/restart")]
        public async Task<IActionResult> RestartRoom(string code)
        {
            await gameService.RestartRoomAsync(code, User.GetUserId());
            return NoContent();
        }

        [EnableRateLimiting("room-lookup")]
        [HttpPost("join")]
        public async Task<IActionResult> JoinRoom(JoinRoom dto)
        {
            var result = await roomService.JoinRoomAsync(dto);

            return Ok(result);
        }

        [Authorize]
        [HttpDelete("{code}")]
        public async Task<IActionResult> DeleteRoom(string code)
        {
            await roomService.DeleteRoomAsync(code, User.GetUserId());
            return NoContent();
        }

        [Authorize]
        [HttpPatch("{code}/visibility")]
        public async Task<IActionResult> UpdateVisibility(string code, [FromBody] UpdateRoomVisibility dto)
        {
            var result = await roomService.UpdateVisibilityAsync(
                code,
                dto.RoomVisibility,
                User.GetUserId());

            return Ok(result);
        }
    }
}
