namespace WikiTerra.Importer;

public sealed class ImporterOptions
{
    public int? LimitBosses { get; init; }
    public int? LimitEnemies { get; init; }
    public int? LimitItems { get; init; }
    public bool SkipImages { get; init; }
    public bool ImagesOnly { get; init; }
    public bool Translate { get; init; }
    public bool TranslateOnly { get; init; }
    public int? TranslateLimit { get; init; }
    public bool ShowHelp { get; init; }
    public string ConnectionString { get; init; } =
        "Server=localhost;Port=3306;Database=wiki_terra;User Id=root;Password=root;AllowUserVariables=true;";
    public string MediaDirectory { get; init; } = "";

    public const string HelpText = """
        WikiTerra importer — carga contenido vanilla de terraria.wiki.gg en MySQL.

        Uso:
          dotnet run --project tools/WikiTerra.Importer -- [opciones]

        Opciones:
          --limit-bosses N    Importa solo los primeros N jefes
          --limit-enemies N   Importa como máximo N enemigos
          --limit-items N     Importa como máximo N ítems
          --skip-images       No descarga imágenes (deja la caché como está)
          --images-only       Solo descarga las imágenes que faltan en la caché
          --translate         Traduce al español el contenido importado
          --translate-only    Traduce el contenido existente sin reimportar
          --translate-limit N Limita la traducción a N filas por categoría (pruebas)
          --connection <cs>   Cadena de conexión MySQL
          --media-dir <ruta>  Carpeta destino de las imágenes
          -h, --help          Muestra esta ayuda
        """;

    public static ImporterOptions Parse(string[] args)
    {
        int? bosses = null, enemies = null, items = null;
        var skipImages = false;
        var imagesOnly = false;
        var translate = false;
        var translateOnly = false;
        int? translateLimit = null;
        var help = false;
        var connection = "";
        var mediaDir = "";
        var defaultConnection =
            "Server=localhost;Port=3306;Database=wiki_terra;User Id=root;Password=root;AllowUserVariables=true;";

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "-h" or "--help":
                    help = true;
                    break;
                case "--skip-images":
                    skipImages = true;
                    break;
                case "--images-only":
                    imagesOnly = true;
                    break;
                case "--translate":
                    translate = true;
                    break;
                case "--translate-only":
                    translateOnly = true;
                    break;
                case "--translate-limit" when i + 1 < args.Length:
                    translateLimit = int.TryParse(args[++i], out var tl) ? tl : null;
                    break;
                case "--limit-bosses" when i + 1 < args.Length:
                    bosses = int.TryParse(args[++i], out var b) ? b : null;
                    break;
                case "--limit-enemies" when i + 1 < args.Length:
                    enemies = int.TryParse(args[++i], out var e) ? e : null;
                    break;
                case "--limit-items" when i + 1 < args.Length:
                    items = int.TryParse(args[++i], out var it) ? it : null;
                    break;
                case "--connection" when i + 1 < args.Length:
                    connection = args[++i];
                    break;
                case "--media-dir" when i + 1 < args.Length:
                    mediaDir = args[++i];
                    break;
                default:
                    Console.Error.WriteLine($"Argumento desconocido: {arg}");
                    break;
            }
        }

        return new ImporterOptions
        {
            LimitBosses = bosses,
            LimitEnemies = enemies,
            LimitItems = items,
            SkipImages = skipImages,
            ImagesOnly = imagesOnly,
            Translate = translate,
            TranslateOnly = translateOnly,
            TranslateLimit = translateLimit,
            ShowHelp = help,
            ConnectionString = string.IsNullOrWhiteSpace(connection) ? defaultConnection : connection,
            MediaDirectory = mediaDir
        };
    }
}
