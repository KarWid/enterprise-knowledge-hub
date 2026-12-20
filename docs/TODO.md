# TODO

- [x] Protect document diagnostics with `DocumentDiagnostics:Enabled` and the `Documents.Diagnostics` policy. All four document query handlers use the shared access service. Diagnostics require an authenticated `OrganizationOwner` in the validated current Organization; other readable roles receive basic document responses and cannot access text/chunk previews. Extraction and chunking continue independently of diagnostics access.

- [x] Hide document preview actions when diagnostics access is denied. The action menu uses the optional chunking metadata as the current full diagnostics view marker. Content preview additionally requires completed extraction; chunk preview requires completed chunking. Backend policy checks remain authoritative.

- [ ] Report embedding token usage per Organization. Sum Azure-reported input
  tokens once per provider request, including retries that report usage.
  Deduplicate repeated writes for the same request ID and show attempts with
  missing usage as unknown. Each retry can consume a new local rate-limit
  reservation. Keep those token estimates separate from reported usage, and
  use Azure Cost Management for billed costs.
  [Document embedding token statistics](DocumentEmbeddings.md#token-statistics)

- [ ] Hide navigation items, views, and actions when the user's role does not
  grant access in the selected Organization. Use the role from the current
  Organization membership where access is Organization-scoped. The backend
  remains responsible for authorization.

- [ ] Add a reusable loading indicator for `ChatsPage` while the selected
  Organization is being resolved. Use a dedicated loading state so the page
  can render `OrganizationChats` once an Organization is available.

- [ ] Stream chat answers so the UI can display text as it is generated.
  Evaluate streaming over HTTP with Server-Sent Events and how to finalize
  the saved conversation turn with verified citations.

- [ ] Put Azure OpenAI behind a private endpoint for production. Connect App Service to the virtual network for outbound traffic and link the `privatelink.openai.azure.com` private DNS zone so the existing OpenAI hostname resolves privately. Verify that the API can generate embeddings over the private connection using its managed identity, then disable public network access on the OpenAI account. [Azure OpenAI private networking](https://learn.microsoft.com/en-us/azure/ai-services/cognitive-services-virtual-networks)

  **Video talking point** — “The demo API calls Azure OpenAI over its public endpoint and authenticates with its managed identity. In production, I’d route that same call over a private Azure network and turn off public access to the OpenAI account.”
