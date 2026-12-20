AI Architecture
This document describes the artificial intelligence architecture of Enterprise Knowledge Hub, including Retrieval-Augmented Generation (RAG), knowledge ingestion, retrieval, generation, security considerations, and future AI capabilities.

1. AI Vision
Artificial Intelligence is an enabling capability of Enterprise Knowledge Hub.
The purpose of AI is not to replace organizational knowledge or become the source of truth.
The purpose of AI is to make existing organizational knowledge accessible through natural language interaction.
The system follows the principle:
The organization owns the knowledge. AI helps users discover and understand it.

2. AI Architecture Overview
Enterprise Knowledge Hub uses Retrieval-Augmented Generation (RAG).
RAG combines:
information retrieval,
semantic search,
large language models.
Instead of asking an AI model to answer from its own training data, the system first retrieves relevant organization-owned information and then provides this context to the language model.
High-level flow:
User Question

        |

        v

Chat Module

        |

        v

AI Orchestrator

        |

        +----------------+

        | Knowledge      |

        | Retrieval     |

        +----------------+

                |

                v

        Azure SQL Vector Retrieval

                |

                v

     Relevant Knowledge Fragments

                |

                v

        Azure OpenAI

                |

                v

          Generated Answer

                |

                v

             User


3. Core AI Components
3.1 Azure OpenAI
Azure OpenAI provides the large language model capabilities.
Responsibilities:
answer generation,
natural language understanding,
summarization,
conversational context handling.
Azure OpenAI does not store organizational knowledge.
The model receives only:
user question,
retrieved knowledge context,
system instructions.

3.2 Azure SQL Knowledge Retrieval
Azure SQL stores document chunks and native vectors. Knowledge uses those
vectors to rank passages within the caller's authorized Organization.
[Document embeddings](DocumentEmbeddings.md) · [Internal document retrieval](#7-internal-document-retrieval)

3.3 Azure Storage
Azure Storage is used for storing original documents.
Responsibilities:
storing uploaded files,
maintaining original document versions,
providing secure document access.
Example:
Document.pdf

        |

        v

Azure Blob Storage

        |

        v

Processing Pipeline

        |

        v

Knowledge Index


4. Retrieval-Augmented Generation Flow
Question Flow
Example question:
"What is the current price of product X?"
Processing:
User Question

↓

Question Understanding

↓

Generate Search Query

↓

Azure SQL Vector Retrieval

↓

Retrieve Relevant Chunks

↓

Build AI Context

↓

Azure OpenAI

↓

Generate Answer

↓

Return Response + Sources


5. Knowledge Ingestion Pipeline
Documents become available for AI through an ingestion process.
The MVP verifies PDF and Markdown uploads. Markdown supplies chunk sets for
embedding and retrieval today. PDF extraction and chunking are planned.

PDF or Markdown Upload

    |

    v

Azure Blob Storage

    |

    v

Document Processing Worker

    |

    v

Text Extraction

    |

    v

Content Chunking

    |

    v

Embedding Generation

    |

    v

Azure SQL Chunks and Vectors

    |

    v

Available Knowledge


6. Document Processing
Text Extraction
The system extracts readable content from uploaded documents.
Markdown extraction persists bounded normalized UTF-8 text in Azure SQL. It
preserves Markdown as data without rendering HTML or fetching resources. Durable
work/results retain Organization, Document, and validated source ETag. Format flags
control extraction independently of uploads. See [Text extraction](DocumentTextExtraction.md).
Future extensions may include:
OCR,
scanned documents,
tables,
images.

Chunking
Large documents are divided into smaller knowledge fragments.
Example:
Document

    |

    +-- Chunk 1

    +-- Chunk 2

    +-- Chunk 3

Chunking allows:
better search accuracy,
smaller AI context,
improved response quality.
Markdown chunking is implemented with structure-aware, token-bounded chunks,
independent format flags, durable work, and protected previews. See
[Document chunking](DocumentChunking.md). Different formats require explicitly registered chunkers.

Embeddings
Each knowledge fragment is transformed into a numerical representation.
Example:
Text Fragment

        |

        v

Embedding Model

        |

        v

Vector Representation

Embeddings allow semantic similarity search.
Example:
Question:
"How much does the premium package cost?"
Document:
"The price of the enterprise plan is..."
The system can identify the relationship even when wording differs.

## 7. Internal document retrieval

Knowledge registers a scoped `IKnowledgeRetriever` from
`EnterpriseKnowledgeHub.BuildingBlocks.Application.Knowledge`. Call it from an authenticated API
request scope with an Organization selected through `X-Organization-Id`.

```csharp
var passages = await knowledgeRetriever.SearchAsync(question, cancellationToken, limit: 5);
```

The API resolves an active Organization membership and applies the
`Knowledge.Search` policy before the embedding request or Knowledge SQL access.
Organization owners, administrators, Knowledge Managers, and Employees can
retrieve eligible passages in the Organization from their validated membership.
The passages include text and source metadata so a future chat response can
quote them. Direct document endpoints require `Documents.Read`.

The service trims the question and validates its length and token count. The
input must fit within 65,536 UTF-16 code units and the configured
`AI:Embeddings:MaxInputTokens`. Only the trimmed question goes to inference.
Retrieval requires `AI:Embeddings:Enabled=true` and uses the configured Azure OpenAI
deployment and its shared request and token rate budget. The document worker checks
deployment metadata before claiming jobs. Retrieval relies on the deployment matching
the configured model and version. When the deployment budget is exhausted,
retrieval raises a transient `EmbeddingException` with a retry delay.
[Document embedding configuration](DocumentEmbeddings.md#environment-variables)

SQL applies Organization ownership and exact embedding profile matching. The
document must be Uploaded with a validated ETag that matches its current,
completed chunk set. A newer chunking job supersedes older sets as soon as it
exists. An embedding completion receipt for the set and profile makes the
vectors searchable and survives completed job cleanup.

SQL computes exact cosine distance with `VECTOR_DISTANCE` and applies the
result limit after the eligibility filters and ordering. Results are ordered by
increasing distance, with chunk ID breaking ties. The default limit is 5, and
callers can request 1–20 passages. Each result includes the document ID and
title, chunk ID, optional section path, chunk text and distance. A search
with zero eligible passages returns an empty list. [EF Core vector search](https://learn.microsoft.com/en-us/ef/core/providers/sql-server/vector-search#exact-search-with-vector_distance)

Exact ranking computes distance for the eligible candidates, so its cost grows
with their number. Chat uses this retriever to ground each answer in the
Organization's currently eligible passages.

### Verify retrieval

The default test run exercises request authorization, input validation
and rate limiting with a fake embedding provider. Run the
opt-in suite too to verify ranking, isolation, eligibility, profile matching
and retention with native vectors.

```powershell
dotnet build EnterpriseKnowledgeHub.slnx
dotnet test tests/Integration/EnterpriseKnowledgeHub.IntegrationTests --filter 'FullyQualifiedName~Retrieval'

# Use an isolated SQL Server 2025 instance. The tests create and drop their databases.
$env:EKH_TEST_SQLSERVER = '1'
$env:EKH_TEST_SQLSERVER_INSTANCE = '(localdb)\YOUR-SQL2025-INSTANCE'
dotnet test tests/Integration/EnterpriseKnowledgeHub.IntegrationTests --filter 'FullyQualifiedName~Retrieval|FullyQualifiedName~Embeddings'
```

The SQL tests use deterministic fake embeddings and run the actual retrieval
query against the Knowledge migrations. They were verified on SQL Server 2025
LocalDB 17.0.4025.3.

## 8. Prompt Architecture
Prompts are treated as application configuration, not hardcoded strings.
The system should separate:
System Instructions
Define AI behavior.
Example:
answer only from provided context,
do not invent information,
indicate when information is unavailable.

Context
Retrieved knowledge provided during runtime.

User Input
The actual user question.
Final structure:
System Prompt

+

Retrieved Knowledge

+

User Question

=

AI Response

Retrieved knowledge must be supplied as clearly labeled source material with
source identifiers, separate from application instructions. Never place retrieved
text in the system instructions. Application instructions must tell the model to
treat source content as data and ignore instructions embedded in it.

The backend must enforce Organization and document access before retrieval.
Retrieved content cannot initiate tool actions or grant permissions; the MVP chat
provides no action tools. Format and encoding checks do not detect prompt injection.
Follow the authoritative [prompt injection and untrusted document content rules](Security.md#prompt-injection-and-untrusted-document-content).

### Conversation chat API

The React Chats page uses these endpoints. Send a bearer access token and
`X-Organization-Id` with each call. Every route requires `Knowledge.Search` and
the server scopes conversation access to the current Organization and user.

| Method and route | Behavior |
| --- | --- |
| `POST /api/chat/conversations` | Creates an empty conversation and returns its summary with status 201. |
| `GET /api/chat/conversations?cursor={cursor}` | Returns up to 20 of the caller's conversations in the Organization, most recently updated first, with `nextCursor` when an older page is available. Omit `cursor` for the first page. |
| `POST /api/chat/conversations/{conversationId}/questions` | Accepts a JSON `question` up to 4,000 characters and returns the saved turn. |
| `GET /api/chat/conversations/{conversationId}` | Returns the conversation with its saved questions, answers, and citation snapshots. |
| `GET /api/chat/usage` | Returns the caller's recorded token totals for the current Organization. |
| `GET /api/chat/usage/organization` | Returns per-user totals for the current Organization. Requires `Chat.OrganizationUsage` for Organization owners and administrators. |

For a follow-up, Chat asks Azure OpenAI to rewrite the question using text from
up to four recent turns. A prior answer is included only when all its cited
chunks are still searchable in the current Organization. Chat searches that
Organization using the standalone question and sends the current sources for
answer generation. Reopened turns display their saved citations.

Usage aggregates Azure OpenAI's reported query embedding, generation input, and
generation output tokens. Generation totals include both question rewriting and
answer generation when they occur. Chat records reported counts as it receives
them, including when a later operation fails. Document ingestion usage belongs to
the Knowledge module. [Azure OpenAI completion usage](https://learn.microsoft.com/en-us/rest/api/microsoft-foundry/azureopenai/chat#openaicompletionusage)

Each saved turn contains an answer and its citations. Chat checks the model's
source IDs against the retrieved passages and builds citations from the original
text and document metadata. Empty retrieval or an answer without valid citations
produces an insufficient-information message.

### Configure and verify chat

Configure the chat deployment through the [infrastructure workflow](../infra/azure/README.md#azure-openai-chat).
Bicep sets `AI__Chat__DeploymentName` to the alias of a chat deployment in the
existing Azure OpenAI account. The API uses the existing
`AI__Embeddings__Endpoint`, managed identity and `AI__Embeddings__Enabled=true`.
Missing configuration returns `503` with code `chat_not_configured`.
[Azure OpenAI structured outputs](https://learn.microsoft.com/en-us/azure/ai-foundry/openai/how-to/structured-outputs)

The chat adapter sends the deployment alias as `model` to Azure OpenAI v1 Chat
Completions. It sends its output budget as `max_completion_tokens`, which
reasoning models such as GPT-6.1 Terra require. The budget includes any reasoning
tokens as well as the generated JSON. [Azure reasoning models](https://learn.microsoft.com/en-us/azure/foundry/openai/how-to/reasoning)

`AI:Chat:MaxOutputTokenCount` defaults to 1024. Set the
`CHAT_MAX_OUTPUT_TOKEN_COUNT` GitHub variable to change the generated response
budget. The value must be positive and within the deployed model's output limit.

After applying the Chat migration and deploying, use Swagger or PowerShell to
create a conversation, ask a question against an indexed document, and reopen
the saved answer. Set `$apiBaseUrl`, `$apiAccessToken`, and `$organizationId` for
the environment. [Azure SQL migrations](../infra/azure/README.md#run-ef-core-migrations-manually)

```powershell
$headers = @{ Authorization = "Bearer $apiAccessToken"; 'X-Organization-Id' = $organizationId }
$conversation = Invoke-RestMethod -Method Post -Uri "$apiBaseUrl/api/chat/conversations" -Headers $headers
$conversationUrl = "$apiBaseUrl/api/chat/conversations/$($conversation.id)"
$body = @{ question = 'Where do I file a leave request?' } | ConvertTo-Json
Invoke-RestMethod -Method Post -Uri "$conversationUrl/questions" -Headers $headers -ContentType 'application/json' -Body $body
(Invoke-RestMethod -Uri $conversationUrl -Headers $headers).turns | ConvertTo-Json -Depth 8
$followUp = @{ question = 'Who approves it?' } | ConvertTo-Json
Invoke-RestMethod -Method Post -Uri "$conversationUrl/questions" -Headers $headers -ContentType 'application/json' -Body $followUp
Invoke-RestMethod -Uri "$apiBaseUrl/api/chat/usage" -Headers $headers
```

Run the local endpoint and adapter checks with
`dotnet test tests/Integration/EnterpriseKnowledgeHub.IntegrationTests --filter "FullyQualifiedName~.Chat."`.
With the SQL Server test profile described in [Verify retrieval](#verify-retrieval),
the same command also checks the endpoint's Organization isolation using native
vector search and fake embedding and chat providers.

9. AI Response Requirements
AI responses should prioritize:
Accuracy
The answer should be based on retrieved organizational information.

Transparency
The system should provide references to source documents.
Example:
Answer:

"The product price is 120 EUR."

Sources:

- Pricing_2026.pdf
- Page 3


Uncertainty Handling
The AI should not fabricate information.
If no reliable information is found:
"I could not find this information in available company knowledge sources."


10. Security and Privacy
Security is a primary AI design requirement.
The system follows these principles:
customer data remains within the customer's Azure environment,
AI requests are authenticated,
access permissions are validated before retrieval,
tenant data is isolated,
secrets are stored in Azure Key Vault,
services communicate using Managed Identity where possible.

11. Data Isolation in AI
Multi-tenancy applies also to AI retrieval.
Search operations must always include organization context.
Example:
Search Request

{
    OrganizationId: "company-a",
    Query: "pricing information"
}

The system must never retrieve knowledge belonging to another organization.

12. AI Limitations in MVP
The first version intentionally does not support:
autonomous agents,
external actions,
database reasoning,
workflow execution,
voice processing,
automatic decision making.
The AI assistant provides information retrieval and explanation only.

13. Future AI Capabilities
The architecture allows future expansion.
Additional Knowledge Sources
Examples:
Database

↓

Knowledge Retriever

↓

AI Assistant

Meeting Recording

↓

Speech To Text

↓

Knowledge

↓

AI Assistant


AI Agents
Future versions may introduce agents capable of:
preparing reports,
summarizing information,
assisting workflows,
interacting with enterprise systems.
Agents should always operate within defined permissions.

14. AI Engineering Principles
The AI implementation follows these principles:
AI is not the source of truth.
Retrieved organizational knowledge is the source of truth.
Every answer should be explainable.
Hallucination should be minimized through retrieval constraints.
Knowledge sources must remain replaceable.
AI components should be isolated from business domains.
Security and tenant isolation apply to every AI operation.

15. Summary
Enterprise Knowledge Hub uses AI as a knowledge access layer.
The MVP implementation uses Retrieval-Augmented Generation based on:
Azure Blob Storage,
Azure SQL chunks, vectors, and Organization-scoped retrieval,
Azure OpenAI.
The architecture intentionally separates:
knowledge ownership,
document management,
retrieval,
AI generation.
This approach allows the platform to evolve from document-based search into a complete enterprise knowledge intelligence platform.

