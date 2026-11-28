Enterprise Knowledge Hub — Architecture
1. Architectural Overview
Enterprise Knowledge Hub is a multi-tenant SaaS application implemented initially as a modular monolith.
The architecture separates:
Identity
Application / API / API Contract
Domain
Persistence
Knowledge processing
AI / Retrieval
Azure infrastructure
The system is designed to keep the first implementation simple while providing clear boundaries for future growth.

2. High-Level Architecture
                        Users
                           │
                           ▼
                  Microsoft Entra
                 / Entra External ID
                           │
                           │ Authentication
                           ▼
                    React Frontend
                           │
                           │ HTTPS / REST
                           ▼
                    ASP.NET Core API
                           │
              ┌────────────┼────────────┐
              │            │            │
              ▼            ▼            ▼
          Identity      Modules      Infrastructure
              │            │            │
              │            │            ├── Azure SQL
              │            │            ├── Blob Storage
              │            │            ├── Azure OpenAI
              │            │            └── Key Vault
              │            │
              └────────────┘


3. Multi-Tenancy
The application is multi-tenant.
The primary tenant boundary is the application-level Organization.
An Organization is not synonymous with a Microsoft Entra tenant.
An organization may authenticate users through:
Microsoft Entra,
Microsoft Entra External ID,
other supported identity mechanisms in the future.
The application owns the relationship between users and organizations.
Identity Provider
       │
       ▼
Application User
       │
       ▼
Membership
       │
       ▼
Organization

All tenant-owned business data must be associated with an Organization.

4. Organization Isolation
Organization isolation is enforced at the application and persistence layers.
Tenant-owned entities must contain an organization boundary, directly or through their aggregate ownership.
Example:
Organization
    │
    ├── Documents
    ├── Knowledge
    ├── Conversations
    └── Memberships

A request must never be allowed to access another organization's data simply by manipulating an identifier.
Tenant context must be established from the authenticated application identity and validated before accessing tenant-owned resources.

5. Identity Architecture
Identity and authorization are separate concerns.
Identity Provider
Microsoft Entra / Microsoft Entra External ID provides authentication.
The application receives a trusted identity from the configured identity provider.
Application Identity
The application maintains its own representation of a user:
ApplicationUser
----------------
Id
ExternalIdentityId
Email
DisplayName
CreatedAt

The external identity identifier should be treated as provider-specific.
The domain must not depend on Microsoft Entra-specific concepts for basic business behavior.

6. Organization Membership
Users belong to organizations through Membership.
ApplicationUser
       │
       │
       ▼
Membership
       │
       ▼
Organization

This allows the same user to belong to multiple organizations if required in the future.
Membership contains business authorization information such as the user's organization role.
Example:
Membership
----------------
UserId
OrganizationId
Role
CreatedAt


7. Authorization
Authorization uses ASP.NET Core policy-based authorization.
Controllers/endpoints should depend on policies rather than hard-coded role checks.
Example:
[Authorize(Policy = Policies.Documents.Upload)]

Business roles are owned by the application.
Initial roles may include:
OrganizationOwner
OrganizationAdmin
Employee
KnowledgeManager
Roles should map to application permissions through authorization policies.

8. Frontend
The frontend is implemented using:
React
TypeScript
Vite
MSAL
Responsibilities include:
user interface,
authentication flow,
organization onboarding,
organization selection where necessary,
chat interface,
document management,
administration UI.
The frontend must not be trusted for authorization.
All authorization decisions are enforced by the backend.

9. Backend
The backend is an ASP.NET Core REST API.
The application starts as a modular monolith.
The API layer uses ASP.NET Core Controllers for endpoint definitions.
Minimal API is not used.
The application layer uses CQRS through the source-generated Mediator library.
Recommended conceptual structure:
src/
  Api/
  Contracts/
  Application/
  Domain/
  Infrastructure/
  Modules/

Modules should own their domain logic and application use cases.
Infrastructure concerns should remain outside the domain layer.

Contracts Project
The Contracts project (EnterpriseKnowledgeHub.Contracts) is a dedicated, dependency-free library containing:
Request DTOs,
Response DTOs,
external-facing data models.
Contracts do not contain domain logic.
Contracts do not reference domain entities.
They form a stable communication boundary between the API, modules, workers, and the frontend.

CQRS
The application layer uses CQRS implemented with the source-generated Mediator library.
Use cases are expressed as commands or queries:
Command — a write operation that changes state.
Query — a read operation that returns data.
Each command and query has a dedicated handler:
IRequestHandler<TCommand, TResult>
IRequestHandler<TQuery, TResult>
Controllers dispatch use cases through IMediator.Send().
Handlers live inside the module that owns the relevant domain concept.
Commands and queries are internal to the module.
Contracts (request/response DTOs) are the public surface exposed through the API.

10. Persistence
The primary relational database is:
Azure SQL Database
Entity Framework Core is used for persistence.
The database is shared between organizations.
The default tenancy model is:
Single database
    ↓
Shared schema
    ↓
OrganizationId on tenant-owned data

Database-per-tenant is not required for the MVP.

11. Blob Storage
Azure Blob Storage stores original uploaded documents.
Anonymous access to Blob Storage is disabled. Its public network endpoint remains reachable for authorized browser uploads.
The frontend must not directly access blobs using storage account keys.
API-managed blob operations use:
React
  ↓
ASP.NET Core API
  ↓
Managed Identity
  ↓
Blob Storage

For document uploads, the browser uses a direct-upload flow so the API never
proxies document bytes:

React
  ↓
ASP.NET Core API authorizes the current Organization and reserves a Document
  ↓
User delegation SAS restricted to one server-generated blob, HTTPS, create-only, and a short lifetime
  ↓
React PUTs the PDF or Markdown document directly to Blob Storage
  ↓
BlobCreated (Event Grid schema) reaches an authenticated API webhook
  ↓
Webhook commits an inbox notification in Azure SQL before acknowledging it
  ↓
An API BackgroundService verifies the reserved blob and marks the Document as Uploaded

The API creates the user delegation SAS with its Managed Identity; the browser
never receives a storage account key. The direct PUT requires a Blob Storage
CORS rule limited to the configured web application origin. The browser observes
the status through an authorized GET endpoint and is not responsible for completion.
The worker runs in the existing Always On App Service, with atomic database leases,
bounded retries, and an inbox dead-letter state. No separate worker deployment is used.
It resolves ownership from the exact reserved blob reference, not a current user.
Deadline reconciliation uses the same finalizer when events are missing or delayed.
Uploaded means basic format/size checks passed; malware scanning is not enabled.
Eligible Markdown verification atomically schedules separate durable extraction.
See [Document upload operations](DocumentUploads.md) for the
lease, cleanup, delayed-event, and future validation-gate policies.

Storage is separated by responsibility. The original application account holds
documents and remains the Event Grid system topic's source. A dedicated Standard
GPv2, Hot, LRS account holds undeliverable Event Grid notifications in the private
`document-upload-events-deadletter` container. The topic identity receives Blob
Data Contributor only on that dedicated account; the API identity retains access
to document storage. The webhook source validation and browser upload endpoint
continue to use the original account. Inbox DeadLetter rows in SQL remain a
separate mechanism for failures after the webhook has accepted an event.

12. Knowledge Processing
Uploads support PDF and UTF-8 Markdown through the Knowledge format catalog.
Documents:EnabledFormats boolean flags control new reservations; an authorized
capabilities endpoint supplies the UI's accepted extensions and size limit.
Reservation responses supply the backend-selected content type. Event Grid uses
the document prefix and PutBlob filter; the webhook and reservation lookup enforce
supported canonical paths. Original files share the existing storage and schema.
Format-specific upload verification and durable Markdown extraction are implemented.
Extraction runs in a separate BackgroundService in the same API and persists bounded
Organization/source-owned text in KnowledgeDbContext with leases and retries.
PDF extraction is disabled. Markdown chunking is implemented as a separate durable
BackgroundService with SQL-owned chunk sets. A separate embedding BackgroundService
consumes persisted chunks and stores native SQL vectors. See [Document embeddings](DocumentEmbeddings.md).
See [Document chunking](DocumentChunking.md).
See [Document text extraction](DocumentTextExtraction.md).
The conceptual pipeline is:
PDF or Markdown Upload
    ↓
Blob Storage
    ↓
Document Processing
    ↓
Text Extraction
    ↓
Chunking
    ↓
Embedding Generation
    ↓
Azure SQL chunks and vectors

The processing pipeline should preserve organization ownership throughout the entire process.

13. Retrieval-Augmented Generation
The chat uses Retrieval-Augmented Generation.
User Question
      ↓
Authorization
      ↓
Organization Context
      ↓
Organization-scoped SQL vector retrieval
      ↓
Relevant Chunks
      ↓
Azure OpenAI
      ↓
Grounded Response
      ↓
Sources / Citations

Retrieval must be organization-aware.
The AI layer must never be allowed to retrieve data belonging to another organization.

14. Azure SQL Vector Retrieval
The MVP will store chunks and vectors in the existing Azure SQL database, replacing
the earlier Azure AI Search plan to avoid a separate search service. Vector storage
and retrieval are not implemented in the extraction slice. The application must
enforce Organization/document access in SQL before supplying chunks to Azure OpenAI.
Planned ownership/source metadata includes:
OrganizationId
DocumentId
DocumentName
ChunkId
Content

Similarity queries must be filtered by the validated current Organization context.

15. Azure OpenAI
Azure OpenAI is used for:
embeddings,
answer generation,
other AI capabilities introduced later.
The model is not responsible for authorization.
The application determines which information can be sent to the model.
The AI layer receives only information that has already passed application-level authorization and retrieval filtering.

16. Managed Identity
Azure Managed Identity is the preferred authentication mechanism for Azure-to-Azure communication.
Where supported:
App Service
    ↓
Managed Identity
    ↓
Azure resource

The application should avoid storing long-lived Azure service credentials.

17. Key Vault
Azure Key Vault stores secrets and sensitive configuration that cannot be replaced by managed identity.
Applications should access Key Vault using Managed Identity.
Secrets must not be committed to source control.

18. Observability
The initial platform uses:
Application Insights
Azure Monitor
The application should provide structured logging and sufficient telemetry to diagnose:
authentication failures,
authorization failures,
document processing failures,
AI retrieval failures,
AI generation failures,
unexpected system errors.
Logs must not contain unnecessary customer-sensitive content.

19. Infrastructure as Code
Azure infrastructure is managed through Infrastructure as Code.
Infrastructure should be reproducible across environments.
The initial environments may include:
Development
Test
Production

The exact IaC technology is an implementation decision and should remain independent from the domain model.

20. Architectural Principles
Domain First
Business rules belong in the domain/application layers rather than controllers or Azure-specific services.
Identity Is Not the Tenant
Microsoft Entra identifies users.
The application owns Organizations and Memberships.
Authorization Is Application-Owned
The application determines what a user can access.
Tenant Isolation Is Mandatory
Every tenant-owned operation must execute within an explicit organization context.
Azure Services Are Infrastructure
Azure SQL, Blob Storage, Azure OpenAI, and Key Vault should not leak into the domain model.
Prefer Managed Services
Use Azure managed services instead of implementing infrastructure capabilities ourselves.
Avoid Premature Distribution
The system starts as a modular monolith.
Service extraction should only happen when there is a concrete architectural or operational reason.

