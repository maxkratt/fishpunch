using System;
using System.Collections.Generic;
using Steamworks;
using Steamworks.Data;
using UnityEngine;

namespace FishPunch.Samples
{
    /// <summary>
    /// Fetches and caches players' small Steam avatars as textures, for the sample panels.
    /// </summary>
    /// <remarks>Create one per panel and dispose it in the panel's <c>OnDestroy</c>, which destroys the textures.</remarks>
    public sealed class SteamAvatars : IDisposable
    {
        private readonly Dictionary<ulong, Texture2D> _avatarsBySteamId = new();
        private readonly HashSet<ulong> _requestedSteamIds = new();
        private bool _isDisposed;

        /// <summary>
        /// Gets a player's avatar, starting its fetch when it is not cached yet.
        /// </summary>
        /// <returns>The avatar, or null while it loads or when the player has none.</returns>
        public Texture2D Get(ulong steamId)
        {
            if (_avatarsBySteamId.TryGetValue(steamId, out Texture2D avatar))
                return avatar;

            Request(steamId);

            return null;
        }

        /// <summary>
        /// Gets a player's Steam name. Steam may not know a stranger's name yet, so this asks it to fetch it, and a later call reads it.
        /// </summary>
        public static string GetName(ulong steamId)
        {
            if (!SteamClient.IsValid)
                return steamId.ToString();

            Friend friend = new(steamId);
            string name = friend.Name;

            if (string.IsNullOrEmpty(name) || name == "[unknown]")
            {
                SteamFriends.RequestUserInformation(steamId, true);

                return steamId.ToString();
            }

            return name;
        }

        public void Dispose()
        {
            _isDisposed = true;

            foreach (Texture2D avatar in _avatarsBySteamId.Values)
                UnityEngine.Object.Destroy(avatar);

            _avatarsBySteamId.Clear();
        }

        private async void Request(ulong steamId)
        {
            if (!SteamClient.IsValid || !_requestedSteamIds.Add(steamId))
                return;

            Image? image = await SteamFriends.GetSmallAvatarAsync(steamId);

            // The panel may have closed while Steam fetched the image.
            if (_isDisposed)
                return;

            if (image is Image avatarImage)
                _avatarsBySteamId[steamId] = ToTexture(avatarImage);
            else
                _requestedSteamIds.Remove(steamId);
        }

        private static Texture2D ToTexture(Image image)
        {
            int width = (int)image.Width;
            int height = (int)image.Height;
            int rowBytes = width * 4;

            // Steam's rows run top to bottom and a texture's bottom to top, so the rows are reversed.
            byte[] textureBytes = new byte[image.Data.Length];

            for (int row = 0; row < height; row++)
                Buffer.BlockCopy(image.Data, row * rowBytes, textureBytes, (height - 1 - row) * rowBytes, rowBytes);

            Texture2D texture = new(width, height, TextureFormat.RGBA32, mipChain: false);
            texture.LoadRawTextureData(textureBytes);
            texture.Apply();

            return texture;
        }
    }
}
