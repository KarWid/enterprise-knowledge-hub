# Solved problems

Notes for discussing engineering decisions and obstacles in interviews.

## Organization isolation in RTK Query caching

### Context and risk

Users can belong to multiple Organizations and switch the active Organization.
The API receives the selected Organization through the `X-Organization-Id` header
and validates access on the backend.

Originally, shared request preparation supplied this header from Redux state.
However, RTK Query identifies cached data by endpoint name and serialized query
arguments. Headers added in `prepareHeaders` do not automatically affect that
identity. Two calls to `getDocuments()` could therefore share a cache entry even
when their requests target different Organizations. This could display a previous
Organization's cached documents after switching Organizations; it is a frontend
cache isolation risk, not evidence that backend authorization was bypassed.

### Implemented solution

- Include `X-Organization-Id` explicitly in document query arguments. This creates
  separate cache entries for each Organization and makes Organization selection
  changes update query subscriptions.
- Let generated endpoints send that same argument as the HTTP header.
- Preserve explicitly supplied Organization headers in `requestHeaders.ts`;
  populate the header from Redux only when no explicit header exists.
- Use `currentData` when displaying Organization-owned query results so data
  from previous hook arguments is not displayed while new arguments load.
- Skip Organization-owned queries when no Organization is selected.

Preserving the header also prevents an asynchronous race: a request starts for
Organization A, token acquisition awaits, and the user switches to B. Overwriting
the header with B at that point could put B's response into A's cache entry.
The request header must stay consistent with the Organization in its query args,
including during retries.

### Interview explanation

"I identified that selecting the correct Organization for HTTP requests was not
enough: our frontend cache also needed that Organization in its identity. I added
it to query arguments, preserved the corresponding header across asynchronous
token acquisition, and used current-argument data in the UI. Backend membership
checks remained the authoritative access boundary."

### Possible follow-up: shared Organization-aware API hooks

The current solution requires call sites to supply the Organization argument.
A shared API facade could read the selected Organization, add it to generated
query arguments, skip requests without a selection, and expose `currentData`.
Components could then call `useOrganizationDocumentsQuery()` without knowing
the HTTP header name. Mutation wrappers should capture the Organization when
the operation starts and preserve it for subsequent steps of that operation.

This is a proposed refinement, not an implemented change. Adding the header
only in `baseQuery` would still be too late to change RTK Query's cache identity.
Avoid a serializer that reads mutable global store state: cache identity should
be derived consistently from the arguments of each subscription and request.

References:

- [RTK Query cache behavior](https://redux.js.org/toolkit/rtk-query/usage/cache-behavior)
- [RTK Query createApi and serializeQueryArgs](https://redux.js.org/toolkit/rtk-query/api/createApi)

Relevant code:

- `src/Web/src/services/api/requestHeaders.ts`
- `src/Web/src/features/documents/services/useDocumentUpload.ts`
- `src/Web/src/features/documents/services/useDocumentsPage.ts`

## Project references and assembly dependency tests

### Context and risk

A `ProjectReference` in a `.csproj` adds a dependency to the build graph. The
compiled DLL records the assembly references needed by its metadata and code.
An unused project reference can therefore be absent from the DLL's assembly
references. If code uses a type from a different assembly in a method signature,
for example, that dependency is visible through `Assembly.GetReferencedAssemblies()`.
[MSBuild project items](https://learn.microsoft.com/en-us/visualstudio/msbuild/common-msbuild-project-items#projectreference) · [Assembly references in .NET](https://learn.microsoft.com/en-us/dotnet/api/system.reflection.assembly.getreferencedassemblies?view=net-10.0)

### Implemented solution

The architecture tests discover production projects from the solution and check
the `ProjectReference` entries declared in their project files. This caught an
unused reference from `EnterpriseKnowledgeHub.Application` to
`EnterpriseKnowledgeHub.Contracts`, which was removed. The production API host
owns the reference to API contracts. [ProjectReferenceTests.cs](../tests/Architecture/EnterpriseKnowledgeHub.ArchitectureTests/ProjectReferenceTests.cs)

### Interview explanation

"I checked project files because our architecture rule applies as soon as someone
declares a dependency. An assembly-based check would flag the dependency once
the compiled code references a type from the other project. The project-file
test caught an unused dependency before any code used it."

## Separate permissions for knowledge search and document access

### Context and risk

The first generated retrieval implementation checked `Documents.Read` before
embedding a question. That policy covers direct access to document endpoints
and excludes the `Employee` role. As a result, employees with an active
Organization membership could not search for passages to cite in chat.

### Implemented solution

Retrieval now checks `Knowledge.Search`. Organization owners, administrators,
Knowledge Managers, and Employees can retrieve eligible passage text and source
metadata within their authorized Organization. The service validates active
membership before embedding the question, and SQL scopes retrieval to that
Organization. Direct document endpoints require `Documents.Read`.
[Knowledge search authorization](../src/Api/EnterpriseKnowledgeHub.Api/Authorization/KnowledgeSearchAccessService.cs)

Tests verify that an Employee receives passage text from their Organization,
gets denied when selecting an Organization they do not belong to, and receives
`403 Forbidden` from the document list endpoint.

### Interview explanation

"The first version reused the document read policy for knowledge search.
I separated the two permissions so employees could retrieve passages to cite
in chat while direct document access stayed restricted. I verified the role
behavior and Organization isolation with integration tests."
