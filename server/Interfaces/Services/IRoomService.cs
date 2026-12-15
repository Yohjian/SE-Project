using QuattroLingo.DTOs.Request;
using QuattroLingo.DTOs.Response;
using QuattroLingo.Enums;
using RoomResponse = QuattroLingo.DTOs.Response.Room;

namespace QuattroLingo.Interfaces.Services
{
    public interface IRoomService
    {
        Task<RoomResponse> CreateRoomAsync(CreateRoom dto, string userId);
        Task<List<RoomResponse>> GetPublicRoomAsync();
        Task<RoomResponse> GetByCodeAsync(string code);
        Task<JoinedRoom> JoinRoomAsync(JoinRoom dto);
        Task<List<RoomResponse>> GetMyRoomsAsync(string userId);
        Task DeleteRoomAsync(string code, string userId);
        Task<RoomResponse> UpdateVisibilityAsync(string code, Visibility visibility, string userId);
    }
}
