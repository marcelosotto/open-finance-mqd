# syntax=docker/dockerfile:1.7
# Imagem do Validador MQD: ingestor, worker de validação e API, escolhidos por Mqd__Papeis (spec 003).
# A régua vai embutida no assembly Mqd.Regua, então a imagem não baixa as specs (ADR-002).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/ src/
# O contrato da API vai embutido no assembly do serviço e sai em /swagger (spec 010).
COPY openapi/ openapi/
RUN dotnet restore src/Mqd.Host/Mqd.Host.csproj
RUN dotnet publish src/Mqd.Host/Mqd.Host.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Mqd.Host.dll"]
