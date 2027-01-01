# Multi-tenant Knowledge Base with RAG - Technical Deep Dive

This project is a professional-grade Knowledge Base system designed for multi-tenancy, allowing different organizations (tenants) to maintain their own isolated sets of documents and interact with them using an AI-powered Chat interface (RAG - Retrieval-Augmented Generation).

## 🚀 Project Overview

The system allows users to upload documents (PDF, DOCX, TXT), which are then processed and stored in a vector database. Users can then "chat" with these documents, receiving answers based specifically on the content of their uploaded files.

### 🛠 Technology Stack & Justification

#### 1. Backend: .NET 10 (C#)
- **Why:** .NET 10 provides enterprise-grade performance, strong typing, and excellent support for asynchronous operations (async/await), which is critical when handling large file uploads and communicating with AI services.
- **Architecture:** Uses a **Clean Architecture** pattern. This separates the business logic (`Core`) from the technical implementation (`Infrastructure`), making the system easier to maintain and test.

#### 2. Relational Database: SQL Server
- **What it stores:** Users, Tenant metadata, Document metadata (filenames, upload dates), and User-Tenant relationships.
- **Why SQL Server:** For "structured" data (like usernames, passwords, and IDs), a relational database is the gold standard. It ensures **ACID compliance**, meaning your user accounts and tenant settings are always consistent and safe from corruption.
- **How it works here:** It manages the "Administrative" side of the app. When you log in, SQL Server verifies who you are and which `TenantId` you belong to.

#### 3. Vector Database: Qdrant
- **What it stores:** "Embeddings" (mathematical representations of text chunks).
- **Why Qdrant:** Standard databases (like SQL Server) are good at finding exact matches (e.g., "Find document where ID = 5"). However, they are terrible at finding "meaning". Qdrant is a **Vector Database** designed for **Semantic Search**. It can find text that *means* the same thing as the question, even if the exact words are different.
- **How it works:** 
    - Text is converted into a list of numbers (a vector).
    - Qdrant stores these vectors in a high-dimensional space.
    - When a user asks a question, Qdrant calculates the "distance" between the question's vector and the stored document vectors. The "closest" vectors are the most relevant pieces of information.

#### 4. RAG Service: Python (LangChain)
- **Why Python:** Python is the ecosystem for AI. Libraries like LangChain, PyPDF, and Sentence-Transformers are built for Python, making it the only logical choice for the "intelligence" layer.
- **How it works:** It acts as the bridge. It reads the raw file $\rightarrow$ splits it into chunks $\rightarrow$ generates vectors $\rightarrow$ pushes them into Qdrant.

#### 5. Containerization: Docker
- **Why Docker:** This project has a complex "polyglot" architecture (C#, Python, SQL Server, Qdrant). Running this manually on a computer would be a nightmare of version conflicts (e.g., "Python 3.11 is required but you have 3.9").
- **How it works:** Docker wraps each component into an **Image**.
    - The `.NET` image contains the runtime for the API.
    - The `Python` image contains all the AI libraries.
    - The `Qdrant` image is the pre-configured vector engine.
    - This ensures the app runs *exactly* the same way on your partner's laptop, your laptop, or a cloud server.

## ⚙️ Detailed Workflow (The Life of a Document)

### Phase 1: Ingestion (Writing to Memory)
1. **Upload:** User uploads `Manual.pdf` via the React frontend $\rightarrow$ .NET API.
2. **Storage:** .NET API saves the file and creates a record in **SQL Server** (`DocumentID: 101, TenantID: 'Company_A'`).
3. **Processing:** The **Python Service** picks up the file.
4. **Chunking:** The service splits the 50-page PDF into 1,000 small pieces of 500 characters each.
5. **Embedding:** Each piece is sent to an embedding model which turns "The company policy is..." into `[0.12, -0.05, 0.88, ...]`.
6. **Vector Indexing:** These vectors are saved in **Qdrant** under the collection `Company_A`.

### Phase 2: Retrieval (Asking a Question)
1. **Question:** User asks: "What is the vacation policy?"
2. **Query Vector:** The Python service converts this question into a vector.
3. **Semantic Search:** The service asks **Qdrant**: *"Give me the 3 most similar vectors in collection 'Company_A' to this question vector."*
4. **Context Assembly:** Qdrant returns the original text associated with those 3 vectors.
5. **LLM Generation:** The system sends the following to the AI:
   > "You are a helpful assistant. Use only the following context to answer: [Text Chunk 1], [Text Chunk 2], [Text Chunk 3]. Question: What is the vacation policy?"
6. **Final Answer:** The AI provides a precise answer based on the document.

## 🏗 Summary Table

| Component | Technology | Role | Type of Data | Why? |
| :--- | :--- | :--- | :--- | :--- |
| **API** | .NET 10 | Orchestration | Logic/Requests | Performance & Security |
| **Frontend** | React | UI/UX | User Input | Modern, Responsive SPA |
| **Auth/Admin DB** | SQL Server | Management | Structured/Relational | Data Consistency (ACID) |
| **Knowledge DB** | Qdrant | Semantic Search | Unstructured/Vectors | Finding "Meaning" not just "Words" |
| **AI Engine** | Python | Processing | Embeddings/LLM | Best-in-class AI libraries |
| **Infrastructure**| Docker | Deployment | Environment | Portability & Isolation |
