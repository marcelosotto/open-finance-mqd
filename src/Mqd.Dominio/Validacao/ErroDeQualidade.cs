using System.Text.Json;

namespace Mqd.Dominio.Validacao;

/// <summary>Uma linha de erro: a mesma regra no mesmo campo dentro de uma resposta (RN24, RN25).</summary>
/// <param name="Origem">De onde vem a regra.</param>
/// <param name="Campo">Campo normalizado como no oficial (RN22).</param>
/// <param name="TipoOficial">Nome do erro no cliente oficial.</param>
/// <param name="PalavraChave">Palavra-chave do JSON Schema que reprovou.</param>
/// <param name="Ocorrencias">Quantas vezes a regra falhou no campo.</param>
/// <param name="CaminhoDeExemplo">Um caminho real (<c>/data/37/transactionAmount/amount</c>).</param>
/// <param name="ValorMascarado">O valor encontrado, já mascarado.</param>
/// <param name="Esperado">O que a régua pede.</param>
public sealed record ErroDeQualidade(
    OrigemDaRegra Origem,
    string Campo,
    string TipoOficial,
    string PalavraChave,
    int Ocorrencias,
    string CaminhoDeExemplo,
    string ValorMascarado,
    string Esperado);

/// <summary>Uma falha do validador de schema, antes do agrupamento e da máscara.</summary>
/// <param name="PalavraChave">Palavra-chave do JSON Schema.</param>
/// <param name="TipoOficial">Tipo de erro oficial da palavra-chave.</param>
/// <param name="CaminhoDaInstancia">Ponteiro JSON no corpo (<c>/data/0/transactionAmount/amount</c>).</param>
/// <param name="CampoAusente">Em <c>required</c>, o campo que falta.</param>
/// <param name="Valor">O valor no ponteiro, ou nulo em <c>required</c>.</param>
/// <param name="Esperado">O que a régua pede.</param>
public sealed record FalhaDeSchema(
    string PalavraChave,
    string TipoOficial,
    string CaminhoDaInstancia,
    string? CampoAusente,
    JsonElement? Valor,
    string Esperado);
