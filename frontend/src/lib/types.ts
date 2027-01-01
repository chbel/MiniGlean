export type Role = "Member" | "Admin" | "Owner";
export type DocumentStatus = "Queued" | "Processing" | "Ready" | "Failed";

export interface Workspace { id: string; name: string; role: Role }
export interface Me { id: string; name: string; email: string; workspace: Workspace; workspaces: Workspace[] }
export interface Session { accessToken: string; me: Me }

export interface Doc {
  id: string; title: string; fileName: string; extension: string; size: number;
  status: DocumentStatus; error: string | null;
  collectionId: string | null; collectionName: string | null;
  uploadedBy: string | null; canManage: boolean; createdAt: string;
  summary: string | null; suggestedQuestions: string[]; pageCount: number; passageCount: number;
}
export interface Page<T> { items: T[]; total: number }
export interface Passage { id: number; page: number | null; text: string }
export interface Hit { passageId: number; documentId: string; title: string; page: number | null; text: string }
export interface Collection { id: string; name: string; documentCount: number }

export interface Source { number: number; documentId: string; title: string; page: number | null; passageId: number; text: string }
export interface ChatMessage { id: string; role: "User" | "Assistant"; content: string; sources: Source[]; helpful: boolean | null }
export interface ConversationSummary { id: string; title: string; pinned: boolean; updatedAt: string }
export interface Conversation { id: string; title: string; pinned: boolean; messages: ChatMessage[] }

export interface Member { userId: string; name: string; email: string; role: Role; joinedAt: string }
export interface Invitation { id: string; email: string; role: Role; expiresAt: string }
export interface Insights {
  documents: number; passages: number; members: number; questions: number; withoutSources: number;
  helpful: number; notHelpful: number;
  days: { day: string; questions: number }[];
  topDocuments: { id: string; title: string; answers: number }[];
}
