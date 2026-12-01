FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /source
COPY .editorconfig Directory.Build.props global.json ./
COPY src/ src/
COPY README.md ./
COPY demo/Directory.Build.props demo/
COPY demo/SharpMail.Demo.Api/ demo/SharpMail.Demo.Api/
COPY demo/SharpMail.Demo.Business/ demo/SharpMail.Demo.Business/
COPY demo/SharpMail.Demo.Data/ demo/SharpMail.Demo.Data/
RUN dotnet publish demo/SharpMail.Demo.Api -c Debug -o /app
FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "SharpMail.Demo.Api.dll"]
