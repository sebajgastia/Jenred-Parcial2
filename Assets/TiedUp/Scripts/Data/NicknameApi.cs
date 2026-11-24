using System;
using System.Collections;
using Newtonsoft.Json;        // Obligatorio para Newtonsoft
using UnityEngine;
using UnityEngine.Networking; // Obligatorio para UnityWebRequest

// Consumo de una API REST (clase APIs): le pedimos a la PokeAPI un Pokemon al azar
// y usamos su nombre como sugerencia de nickname.
// Esto NO pasa por Photon: es un pedido HTTP directo entre este cliente y la API.

// Replicamos solo los campos del JSON que nos interesan (JsonProperty = nombre en el JSON)
[Serializable]
public class PokemonData
{
    [JsonProperty("id")] public int Id;
    [JsonProperty("name")] public string Name;
}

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

    // Corrutina encargada de la peticion asincrona por red (el juego sigue funcionando mientras tanto)
    private IEnumerator ConsumirApiPokemon(string url, Action<string> onSuccess, Action<string> onError)
    {
        IsBusy = true;
        Debug.Log($"<color=yellow>Consultando a la API: {url} ...</color>");

        // 1. Preparamos la peticion GET usando el protocolo HTTP
        //    (el using asegura que el WebRequest se descarte al terminar)
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = 10;

            // 2. Enviamos la peticion y esperamos (yield) hasta que el servidor responda
            yield return request.SendWebRequest();

            // 3. Validamos posibles errores de red o del servidor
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
                // 4. Si todo salio bien, extraemos el texto plano (JSON bruto)
                string jsonRecibido = request.downloadHandler.text;

                // 5. PARSEO / DESERIALIZACION con Newtonsoft
                PokemonData pokemon = null;
                try
                {
                    pokemon = JsonConvert.DeserializeObject<PokemonData>(jsonRecibido);
                }
                catch (Exception e)
                {
                    Debug.LogError("No se pudo leer la respuesta de la API: " + e.Message);
                }

                // 6. HACER ALGO CON LOS DATOS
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
