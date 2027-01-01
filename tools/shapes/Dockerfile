FROM node:22-slim AS viewer
RUN corepack enable
WORKDIR /viewer
COPY viewer/package.json viewer/pnpm-lock.yaml ./
RUN pnpm install --frozen-lockfile
COPY viewer/ ./
RUN pnpm build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS cli
WORKDIR /src
COPY --from=tree Directory.Packages.props global.json versions.json /src/
COPY --from=tree tools/Directory.Build.props tools/Directory.Build.targets /src/tools/
COPY --from=tree tools/assets/ExlibAssets/ExlibAssets.csproj tools/assets/ExlibAssets/*.cs /src/tools/assets/ExlibAssets/
COPY --from=tree tools/assets/ExlibAssets/Edits/*.cs /src/tools/assets/ExlibAssets/Edits/
# Directory.Packages.props reads exlib's version from its modinfo.
COPY --from=tree lib/src/ExpandedLib/modinfo.json /src/lib/src/ExpandedLib/
COPY --from=tree lib/build/schemas/layout.1.json /src/lib/build/schemas/
COPY --from=game VintagestoryAPI.dll /game/
COPY . /src/tools/shapes/
RUN dotnet publish /src/tools/shapes/ExlibShapes -c Release -p:VINTAGE_STORY=/game -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0
COPY --from=cli /out /app
COPY --from=viewer /viewer/dist /app/ui
ENTRYPOINT ["dotnet", "/app/exlib-shapes.dll", "serve", "--ui", "/app/ui"]
