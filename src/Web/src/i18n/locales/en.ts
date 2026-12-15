const en = {
  app: {
    title: "Enterprise Knowledge Hub",
    pleaseWait: "Please wait...",
  },
  auth: {
    logIn: "Log in",
    logOut: "Log out",
    signInPrompt: "Sign in to continue.",
    currentUserLoadFailure:
      "Something went wrong. Please try again or log out.",
  },
  errorModal: {
    retry: "Retry",
    close: "Close",
    genericMessage: "Something went wrong. Please try again.",
  },
  authenticated: {
    welcome: "Welcome!",
  },
  language: {
    selectorLabel: "Language",
  },
  onboarding: {
    createOrganization: "Create your organization",
    createOrganizationSubtitle: "Set up your organization to get started.",
    companyNameLabel: "Company Name",
    companyNamePlaceholder: "e.g. Acme Corp",
    createOrganizationButton: "Create organization",
    createOrganizationError: "Something went wrong. Please try again.",
    acceptInvitationHeading: "You have a pending invitation",
    acceptInvitationSubtitle:
      "Accept an invitation below to join the organization.",
    acceptInvitationButton: "Accept invitation",
    acceptInvitationError: "Something went wrong. Please try again.",
    accessDeniedHeading: "You don't have access to EnterpriseKnowledgeHub yet.",
    accessDeniedMessage:
      "Your account hasn't been invited to an organization. Please contact your organization administrator.",
  },
  nav: {
    main: "Menu",
    chats: "Chats",
    documents: "Documents",
    usage: "Usage",
  },
  chat: {
    conversations: "Conversations",
    newConversation: "New conversation",
    untitledConversation: "Untitled conversation",
    creating: "Creating conversation…",
    loadingConversations: "Loading conversations…",
    loadingConversation: "Loading conversation…",
    emptyList: "No saved conversations yet.",
    selectConversation: "Start a new conversation or open a saved one.",
    firstQuestion: "Ask a question about your organization’s documents.",
    question: "Your question",
    followUp: "Follow-up question",
    sendQuestion: "Send question",
    waitingForAnswer: "Waiting for an answer…",
    you: "You",
    answer: "Answer",
    citations: "Citations",
    createError: "The conversation could not be created. Try again.",
    listError: "The conversation list could not be loaded.",
    conversationError: "This conversation could not be loaded.",
    sendError: "The answer could not be retrieved. Your question is still in the draft.",
  },
  usage: {
    title: "Chat usage",
    subtitle: "Total tokens recorded for chat in this organization.",
    personal: "Your usage",
    organization: "Organization usage",
    perUser: "Usage by user",
    userId: "User ID",
    queryEmbeddingTokens: "Query embedding tokens",
    generationInputTokens: "Generation input tokens",
    generationOutputTokens: "Generation output tokens",
    refresh: "Refresh",
    loading: "Loading usage…",
    empty: "No chat usage has been recorded yet.",
    error: "Usage could not be loaded. Refresh to try again.",
  },
  documents: {
    title: "Documents",
    subtitle: "Upload and manage knowledge sources for your organization.",
    uploadTitle: "Upload a document",
    uploadDescription: "Supported files: {{formats}}. Maximum size: {{maxSize}} MiB.",
    loadingFormats: "Loading supported file formats...",
    uploadsDisabled: "Document uploads are currently disabled.",
    invalidFile: "Choose a nonempty file with a supported extension within the displayed size limit.",
    chooseFile: "Choose a document",
    upload: "Upload",
    uploading: "Uploading...",
    uploadProgressTitle: "Uploading document",
    uploadProgressMessage: "Keep this tab open until the upload completes.",
    listTitle: "Your documents",
    empty: "No documents have been uploaded yet.",
    uploadedAt: "Uploaded {{date}}",
    refresh: "Refresh",
    actions: "Actions for {{name}}",
    chunking: {
      viewChunks: "View chunks",
      previewTitle: "Document chunks",
      previewError: "The document chunks could not be loaded.",
      position: "Chunk {{index}} of {{count}}.",
      truncated: "Showing the beginning of this chunk.",
      previous: "Previous",
      next: "Next",
      status: {
        NotAvailable: "Chunks unavailable",
        Disabled: "Chunk preparation disabled for this format",
        Paused: "Chunk preparation paused",
        Pending: "Waiting for chunk preparation",
        Processing: "Preparing chunks…",
        Completed: "Chunks prepared",
        Failed: "Chunk preparation failed",
        DeadLetter: "Chunk preparation needs attention",
      },
    },
    extraction: {
      viewText: "View content preview",
      previewTitle: "Document content preview",
      previewError: "The document content preview could not be loaded.",
      characterCount: "Character count: {{count}}.",
      truncated: "Showing the beginning of the document.",
      pollingExpired: "Automatic refresh has paused. Content preparation continues; refresh to check progress.",
      status: {
        NotAvailable: "Content preparation unavailable",
        Disabled: "Content preparation disabled for this format",
        Paused: "Content preparation paused",
        Pending: "Waiting for content preparation",
        Processing: "Preparing content…",
        Completed: "Content prepared",
        Failed: "Content preparation failed",
        DeadLetter: "Content preparation needs attention",
      },
    },
    error: "We couldn't load or upload documents. Please try again.",
    status: {
      PendingForUpload: "Awaiting upload verification",
      Uploaded: "Upload verified",
      Rejected: "Rejected",
      Processing: "Processing",
      Ready: "Ready",
      Failed: "Failed",
      Archived: "Archived",
    },
    verification: {
      verifying:
        "Uploaded—verifying… You can leave this page; verification will continue.",
      pending:
        "Verification is still pending. Return to the document list later to check its status.",
      verified:
        "Upload verification passed. Check the document list for content preparation progress.",
      rejected:
        "The document was rejected: its contents or size do not meet the upload requirements.",
      failed:
        "The upload could not be verified. Check its status before starting a new upload.",
    },
  },
  organization: {
    switchingLocked: "Wait for the document upload to finish before switching organizations.",
    selectLabel: "Select organization",
  },
  health: {
    unreachable: "API unreachable",
    checking: "Checking API\u2026",
    status: "API: {{status}} | DB: {{database}}",
  },
  landing: {
    nav: {
      logIn: "Log in",
    },
    hero: {
      headline: "Your company knowledge, instantly accessible.",
      subheadline:
        "Ask questions about your documents, meetings and internal processes — and get answers in seconds.",
      cta: "Get started",
    },
    howItWorks: {
      title: "How it works",
      step1: "Connect",
      step2: "Ask",
      step3: "Get answers",
    },
    useCases: {
      title: "What can you use it for?",
      documents: {
        title: "Documents",
        description: "Find information across your company documentation.",
      },
      meetings: {
        title: "Meetings",
        description: "Turn conversations into searchable knowledge.",
      },
      processes: {
        title: "Processes",
        description:
          "Quickly find out how things are done in your organization.",
      },
    },
    cta: {
      headline: "Stop searching. Start asking.",
      button: "Get started",
    },
    footer: {
      copyright: "© 2026 Enterprise Knowledge Hub. All rights reserved.",
    },
    chatMockup: {
      userMessage: "What is our vacation policy?",
      aiMessage:
        "Based on your HR documentation, employees are entitled to 26 days of paid leave per year. Unused days can be carried over to the next year, up to a maximum of 10 days.",
      aiLabel: "Knowledge Hub",
    },
  },
} as const;

export default en;
