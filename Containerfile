FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY WinStack/ WinStack/
RUN dotnet restore WinStack/WinStack.csproj
RUN dotnet publish WinStack/WinStack.csproj -c Release -o /out

FROM build AS test
COPY WinStack.Tests/ WinStack.Tests/
RUN dotnet build WinStack.Tests/WinStack.Tests.csproj -c Release
CMD ["dotnet", "test", "WinStack.Tests/WinStack.Tests.csproj", "-c", "Release", "--no-build", "--results-directory", "/test-results", "--logger", "trx"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out/ ./
RUN mkdir /data /logs && chown "$APP_UID" /data /logs
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Storage__Directory=/data
EXPOSE 8080
VOLUME ["/data", "/logs"]
USER $APP_UID
ENTRYPOINT ["/bin/sh", "-c", "if [ \"$RENDER\" = true ]; then echo 'WinStack launching dotnet'; else exec >> /logs/winstack.log 2>&1; fi; exec dotnet WinStack.dll --Logging:LogLevel:Microsoft.AspNetCore.Hosting.Diagnostics=Information"]
