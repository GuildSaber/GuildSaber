{
  description = "GuildSaber development environment";

  inputs.nixpkgs.url = "github:NixOS/nixpkgs/nixos-26.11";

  outputs =
    { nixpkgs, ... }:
    let
      forEachSystem =
        f:
        nixpkgs.lib.genAttrs [ "x86_64-linux" "aarch64-linux" ] (
          system:
          let
            pkgs = nixpkgs.legacyPackages.${system};
          in
          f {
            inherit pkgs;
            dotnet = pkgs.dotnetCorePackages.sdk_11_0-bin;
          }
        );
    in
    {
      packages = forEachSystem ({ dotnet, ... }: { inherit dotnet; });

      checks = forEachSystem (
        { pkgs, dotnet }:
        {
          # Let the SDK resolver apply the roll-forward policy in global.json.
          dotnet-sdk = pkgs.runCommandLocal "check-dotnet-sdk" { } ''
            export DOTNET_CLI_HOME="$TMPDIR" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
            cp ${./global.json} global.json
            ${dotnet}/bin/dotnet --version > "$out"
          '';
        }
      );

      devShells = forEachSystem (
        { pkgs, dotnet }:
        {
          default = pkgs.mkShell {
            packages = [
              dotnet
              (pkgs.writeShellScriptBin "aspire" ''
                exec ${dotnet}/bin/dotnet tool run aspire -- "$@"
              '')
              pkgs.nodejs_24
              pkgs.pnpm
              pkgs.git
              pkgs.docker-client
            ];

            DOTNET_ROOT = "${dotnet}/share/dotnet";
            DOTNET_CLI_TELEMETRY_OPTOUT = "1";
            DOTNET_NOLOGO = "1";
            NODE_EXTRA_CA_CERTS = "${pkgs.cacert}/etc/ssl/certs/ca-bundle.crt";

            # Native dependencies used by the Discord player-card renderer.
            LD_LIBRARY_PATH = pkgs.lib.makeLibraryPath [
              pkgs.stdenv.cc.cc.lib
              pkgs.fontconfig
              pkgs.freetype
              pkgs.zlib
            ];
          };
        }
      );
    };
}
