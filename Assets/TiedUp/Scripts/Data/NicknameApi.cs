using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

[Serializable]
// solo se leen id y nombre de la respuesta
public class PokemonData
{
    [JsonProperty("id")] public int Id;
    [JsonProperty("name")] public string Name;
}

// pide un nombre de Pokemon a la PokeAPI para usar de nickname.
public class NicknameApi : MonoBehaviour
{
    private const string UrlBase = "https://pokeapi.co/api/v2/pokemon/";
    // la linea de abajo es para probar los nombres de respaldo, no decomentar a menos que se quiera probar la funcion
    //private const string UrlBase = "https://pokeapi.invalid/api/v2/pokemon/";

    private static readonly (int Id, string Nombre)[] NombresDeRespaldo =
  {
    (1, "Bulbasaur"), (4, "Charmander"), (7, "Squirtle"),
    (25, "Pikachu"), (133, "Eevee"), (39, "Jigglypuff"),
    (54, "Psyduck"), (143, "Snorlax"), (129, "Magikarp"),
    (37, "Vulpix")
};

    public int PokemonIdElegido { get; private set; }

    public bool IsBusy { get; private set; }

    public void RequestRandomNickname(
        Action<string> onSuccess,
        Action<string> onError)
    {
        if (IsBusy)
            return;

        int idAlAzar = UnityEngine.Random.Range(1, 152);
        string urlFinal = UrlBase + idAlAzar;

        StartCoroutine(ConsumirApiPokemon(urlFinal, onSuccess, onError));
    }

    private IEnumerator ConsumirApiPokemon(
        string url,
        Action<string> onSuccess,
        Action<string> onError)
    {
        IsBusy = true;

        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = 10;

            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.ConnectionError ||
                request.result == UnityWebRequest.Result.ProtocolError)
            {
                Debug.LogWarning(
                    "No se pudo consultar la PokeAPI. " +
                    "Se usara un nombre de respaldo. Error: " +
                    request.error
                );

                UsarNombreDeRespaldo(onSuccess, onError);
            }
            else
            {
                string jsonRecibido = request.downloadHandler.text;
                PokemonData pokemon = null;

                try
                {
                    pokemon = JsonConvert.DeserializeObject<PokemonData>(
                        jsonRecibido
                    );
                }
                catch (Exception e)
                {
                    Debug.LogWarning(
                        "No se pudo leer la respuesta de la PokeAPI: " +
                        e.Message
                    );
                }

                if (pokemon != null && pokemon.Id >= 1 && pokemon.Id <= 151 && !string.IsNullOrWhiteSpace(pokemon.Name))
                {
                    PokemonIdElegido = pokemon.Id;

                    string nombre = pokemon.Name.Trim();
                    nombre = char.ToUpperInvariant(nombre[0]) + nombre.Substring(1);
                    onSuccess?.Invoke(nombre);
                }
                else
                {
                    Debug.LogWarning(
                        "La PokeAPI devolvio una respuesta invalida. " +
                        "Se usara un nombre de respaldo."
                    );

                    UsarNombreDeRespaldo(onSuccess, onError);
                }
            }
        }

        IsBusy = false;
    }

    private void UsarNombreDeRespaldo(Action<string> onSuccess, Action<string> onError)
    {
        if (NombresDeRespaldo.Length == 0)
        {
            if (onError != null)
                onError("No hay nombres de respaldo disponibles.");

            return;
        }

        int indice = UnityEngine.Random.Range(
            0,
            NombresDeRespaldo.Length
        );

        var pokemon = NombresDeRespaldo[indice];
        PokemonIdElegido = pokemon.Id;
        onSuccess?.Invoke(pokemon.Nombre);
    }

    private static readonly Dictionary<int, Sprite> IconosPokemon =
    new Dictionary<int, Sprite>();

    public static IEnumerator CargarIconoPokemon(string avatarId, Action<Sprite> alCargar)
    {
        if (!int.TryParse(avatarId, out int id) || id < 1 || id > 151)
            yield break;

        if (IconosPokemon.TryGetValue(id, out Sprite icono) && icono != null)
        {
            alCargar?.Invoke(icono);
            yield break;
        }

        string url = $"https://raw.githubusercontent.com/PokeAPI/sprites/master/sprites/pokemon/{id}.png";
        using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(url))
        {
            request.timeout = 10;
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"No se pudo cargar el ícono del Pokémon {id}: {request.error}");
                yield break;
            }

            Texture2D textura = DownloadHandlerTexture.GetContent(request);
            if (IconosPokemon.TryGetValue(id, out icono) && icono != null)
            {
                UnityEngine.Object.Destroy(textura);
            }
            else
            {
                textura.filterMode = FilterMode.Point;
                icono = Sprite.Create(
                    textura,
                    new Rect(0, 0, textura.width, textura.height),
                    new Vector2(0.5f, 0.5f),
                    Mathf.Max(textura.width, textura.height) / 0.5f);
                IconosPokemon[id] = icono;
            }

            alCargar?.Invoke(icono);
        }
    }
}
