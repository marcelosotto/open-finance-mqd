using NetArchTest.Rules;

namespace Mqd.Testes.Arquitetura;

/// <summary>FR-017: o domínio não depende de leitor OpenAPI, biblioteca de JSON Schema nem dos outros projetos.</summary>
public sealed class FronteirasTests
{
    [Fact]
    public void Dominio_nao_depende_de_infraestrutura()
    {
        var resultado = Types.InAssembly(typeof(Mqd.Dominio.Regua.Regua).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny("Mqd.Regua", "Mqd.Ferramentas", "Microsoft.OpenApi", "Json.Schema", "Json.More")
            .GetResult();

        Assert.True(resultado.IsSuccessful, string.Join(", ", resultado.FailingTypeNames ?? []));
    }

    [Fact]
    public void Conversao_nao_depende_do_leitor_nem_da_ferramenta()
    {
        var resultado = Types.InAssembly(typeof(Mqd.Regua.Conversao.ConversorDeSchema).Assembly)
            .That().ResideInNamespace("Mqd.Regua.Conversao")
            .ShouldNot()
            .HaveDependencyOnAny("Microsoft.OpenApi", "Json.Schema", "Mqd.Ferramentas", "Mqd.Regua.Leitura", "Mqd.Regua.Geracao")
            .GetResult();

        Assert.True(resultado.IsSuccessful, string.Join(", ", resultado.FailingTypeNames ?? []));
    }

    [Fact]
    public void Validacao_nao_depende_do_leitor_nem_da_ferramenta()
    {
        var resultado = Types.InAssembly(typeof(Mqd.Validacao.ValidadorDeResposta).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny("Microsoft.OpenApi", "Mqd.Ferramentas", "Mqd.Regua.Leitura", "Mqd.Regua.Geracao", "Mqd.Regua.Exemplos")
            .GetResult();

        Assert.True(resultado.IsSuccessful, string.Join(", ", resultado.FailingTypeNames ?? []));
    }

    [Fact]
    public void Dominio_nao_conhece_o_broker_nem_o_banco()
    {
        var resultado = Types.InAssembly(typeof(Mqd.Dominio.Ingestao.ConferenciaDoEnvelope).Assembly)
            .ShouldNot()
            .HaveDependencyOnAny("Confluent.Kafka", "Microsoft.AspNetCore", "Mqd.Servico", "Mqd.Validacao")
            .GetResult();

        Assert.True(resultado.IsSuccessful, string.Join(", ", resultado.FailingTypeNames ?? []));
    }
}
