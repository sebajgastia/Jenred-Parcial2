using System;
using System.Collections;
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

// pide un nombre de Pokemon a la PokeAPI para usar de nickname
public class NicknameApi : MonoBehaviour
{
    private string urlBase = "https://pokeapi.co/api/v2/pokemon/";

    public bool IsBusy { get; private set; }

    public void RequestRandomNickname(Action<string> onSuccess, Action<string> onError)
    {
        if (IsBusy) return;
        int idAlAzar = UnityEngine.Random.Range(1, 152);
        string urlFinal = urlBase + idAlAzar;
        StartCoroutine(ConsumirApiPokemon(urlFinal, onSuccess, onError));
    }

    // GET a la API y parseo del JSON
    private IEnumerator ConsumirApiPokemon(string url, Action<string> onSuccess, Action<string> onError)
    {
        IsBusy = true;

        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = 10;

            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.ConnectionError
                ||
                request.result == UnityWebRequest.Result.ProtocolError)
            {
                Debug.LogError($"Error al consultar la API: {request.error} " +
                               $"(Codigo HTTP: {request.responseCode})");
                if (onError != null) onError(request.error);
            }
            else
            {
                string jsonRecibido = request.downloadHandler.text;

                PokemonData pokemon = null;
                try
                {
                    pokemon = JsonConvert.DeserializeObject<PokemonData>(jsonRecibido);
                }
                catch (Exception e)
                {
                    Debug.LogError("No se pudo leer la respuesta de la API: " + e.Message);
                }

                if (pokemon != null && !string.IsNullOrEmpty(pokemon.Name))
                {
                    string nombre = char.ToUpper(pokemon.Name[0]) + pokemon.Name.Substring(1);
                    if (onSuccess != null) onSuccess(nombre);
                }
                else if (onError != null)
                {
                    onError("Respuesta invalida");
                }
            }
        }

        IsBusy = false;
    }
}
