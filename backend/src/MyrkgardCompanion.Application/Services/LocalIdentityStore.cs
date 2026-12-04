using System.Text.Json;

namespace MyrkgardCompanion.Application.Services;

/// <summary>Quem é o jogador desta sessão do jogo, guardado entre execuções do app.</summary>
public sealed record LocalIdentity(int EntityId, string? Nickname, DateTimeOffset SeenAt);

/// <summary>
/// O jogo só diz quem é o jogador no login e na troca de mapa (<c>MyCharAppear_NT</c>). Quem abre o app
/// com a sessão já em andamento — ou reinicia o app — fica sem identidade até a próxima troca de mapa, e
/// sem ela o medidor não consegue separar a luta do jogador das brigas alheias ao redor.
///
/// Este arquivo guarda a última identidade vista. Ela vale enquanto a sessão do jogo provavelmente é a
/// mesma (<see cref="MaxAge"/>), e qualquer <c>MyCharAppear_NT</c> novo manda nela. Se estiver velha e
/// errada, o pior efeito é o medidor não encontrar lutas do jogador e ficar vazio — nunca atribuir o
/// dano de outra pessoa a ele —, e a próxima troca de mapa conserta sozinha.
/// </summary>
public sealed class LocalIdentityStore(string directory)
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(6);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private string Path => System.IO.Path.Combine(directory, "identity.json");

    /// <summary>Identidade guardada, ou null se não houver uma recente o bastante para confiar.</summary>
    public LocalIdentity? Load()
    {
        try
        {
            if (!File.Exists(Path)) return null;
            var saved = JsonSerializer.Deserialize<LocalIdentity>(File.ReadAllText(Path));
            if (saved is null || saved.EntityId <= 0) return null;
            return DateTimeOffset.UtcNow - saved.SeenAt > MaxAge ? null : saved;
        }
        catch
        {
            return null; // arquivo corrompido: melhor não saber do que saber errado
        }
    }

    public void Save(int entityId, string? nickname)
    {
        if (entityId <= 0) return;
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path, JsonSerializer.Serialize(
                new LocalIdentity(entityId, nickname, DateTimeOffset.UtcNow), Json));
        }
        catch
        {
            // não poder guardar a identidade não pode derrubar o app
        }
    }
}
