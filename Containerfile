FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY WinStack/ WinStack/
RUN dotnet restore WinStack/WinStack.csproj
RUN dotnet publish WinStack/WinStack.csproj -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out/ ./
RUN mkdir /data /logs && chown "$APP_UID" /data /logs
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Storage__Directory=/data
EXPOSE 8080
VOLUME ["/data", "/logs"]
USER $APP_UID
ENTRYPOINT ["/bin/sh", "-c", "exec dotnet WinStack.dll --Logging:LogLevel:Microsoft.AspNetCore.Hosting.Diagnostics=Information >> /logs/winstack.log 2>&1"]
