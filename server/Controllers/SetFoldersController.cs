using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuattroLingo.DTOs.Request;
using QuattroLingo.Extensions;
using QuattroLingo.Interfaces.Services;

namespace QuattroLingo.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/set-folders")]
    public class SetFoldersController(ISetService setService) : ControllerBase
    {
        [HttpGet]
        public async Task<IActionResult> GetFolders() =>
            Ok(await setService.GetFoldersAsync(User.GetUserId()));

        [HttpPost]
        public async Task<IActionResult> CreateFolder([FromBody] FolderRequest request) =>
            Ok(await setService.CreateFolderAsync(User.GetUserId(), request.Name));

        [HttpPut("{folderId:int}")]
        public async Task<IActionResult> RenameFolder(int folderId, [FromBody] FolderRequest request) =>
            Ok(await setService.RenameFolderAsync(User.GetUserId(), folderId, request.Name));

        [HttpDelete("{folderId:int}")]
        public async Task<IActionResult> DeleteFolder(int folderId)
        {
            await setService.DeleteFolderAsync(User.GetUserId(), folderId);
            return NoContent();
        }

        [HttpPut("/api/sets/{setId:int}/folder")]
        public async Task<IActionResult> MoveSet(int setId, [FromBody] MoveSetRequest request)
        {
            await setService.MoveSetAsync(User.GetUserId(), setId, request.FolderId!.Value);
            return NoContent();
        }
    }
}
