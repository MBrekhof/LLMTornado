using LlmTornado.Embedding.Models;
using LlmTornado.VectorDatabases;
using LlmTornado.VectorDatabases.PgVector;
using LlmTornado.VectorDatabases.PgVector.Integrations;

namespace LlmTornado.Tests.VectorDB;

public class PgVectorTest
{
    private const string DefaultConnectionString =
        "Host=localhost;Port=5432;Database=llmtornado;Username=postgres;Password=1Zaqwsx2";

    private TornadoPgVector pgVectorClient = null!;

    private static string ConnectionString =>
        Environment.GetEnvironmentVariable("PGVECTOR_CONNECTION_STRING") ?? DefaultConnectionString;

    [SetUp]
    public async Task Setup()
    {
        pgVectorClient = new TornadoPgVector(
            ConnectionString,
            vectorDimension: 1536,
            metric: SimilarityMetric.Cosine);
        await pgVectorClient.InitializeCollection("golden_data");
    }

    [Test]
    public async Task CreateCollectionTest()
    {
        Assert.That(pgVectorClient.GetCollectionName(), Is.EqualTo("golden_data"));
    }

    [Test]
    public async Task AddDocsPgVectorTest()
    {
        List<VectorDocument> vectorDocuments = new List<VectorDocument>();
        var json = File.ReadAllText("Static/Files/golden_data.json");
        var faissData = Newtonsoft.Json.JsonConvert.DeserializeObject<VectorDbCollection>(json);
        foreach (var entry in faissData!.Entries)
        {
            vectorDocuments.Add(new VectorDocument(entry.Id, entry.Document)
            {
                Embedding = entry.Embedding,
                Metadata = entry.Metadata
            });
        }
        await pgVectorClient.UpsertDocumentsAsync(vectorDocuments.ToArray());
    }

    [Test]
    public async Task QueryPgVectorTest()
    {
        string queryText = "Table 3: Comparison of AttendOut, vanilla Dropout and LayerDrop. Model CoLA QNLI MNLI-mm RoBERTa 62.5 92.0 86.6 + Vanilla 61.3 92.2 86.9 + AttendOut 63.8 93.1 87.8 + LayerDrop 62.1 92.6 87.1 + Attn.LayerDrop 64.2 92.7 87.3";
        TornadoApi api = new TornadoApi(Code.LLmProviders.OpenAi, Environment.GetEnvironmentVariable("OPENAI_API_KEY"));
        var embedding = await api.Embeddings.CreateEmbedding(EmbeddingModel.OpenAi.Gen3.Small, queryText);
        var results = await pgVectorClient.QueryByEmbeddingAsync(embedding, topK: 1, includeScore: true);
        foreach (var doc in results)
        {
            Console.WriteLine($"Id: {doc.Id}, Score: {doc.Score}");
            Console.WriteLine($"Content: {doc.Content.Substring(0, Math.Min(100, doc.Content.Length))}...");
            Console.WriteLine("-----");
            Assert.That(doc.Id, Is.EqualTo("3d238da5-ee32-4397-941d-0bc904e760d4"));
        }
    }

    [Test]
    public async Task GetPgVectorDocTest()
    {
        var docs = await pgVectorClient.GetDocumentsAsync(new[] { "3d238da5-ee32-4397-941d-0bc904e760d4" });
        foreach (var doc in docs)
        {
            Console.WriteLine($"Id: {doc.Id}");
            Console.WriteLine($"Content: {doc.Content.Substring(0, Math.Min(100, doc.Content.Length))}...");
            Console.WriteLine("-----");
            Assert.That(doc.Id, Is.EqualTo("3d238da5-ee32-4397-941d-0bc904e760d4"));
        }
    }
}
