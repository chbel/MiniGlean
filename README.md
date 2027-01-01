# 🧠 Multi-tenant AI Knowledge Base (RAG)

An enterprise-grade Knowledge Base system that allows multiple organizations (tenants) to upload their own documents and interact with them using a private, AI-powered chat interface.

## 🌟 Key Features
- **🔐 Secure Multi-Tenancy**: Complete data isolation. Tenant A can never see Tenant B's documents.
- **🤖 RAG Architecture**: Uses Retrieval-Augmented Generation to provide accurate answers based *only* on uploaded documents, eliminating AI hallucinations.
- **📄 Multi-Format Support**: Process PDF, DOCX, and TXT files.
- **⚡ High Performance**: Built with .NET 10 and a dedicated Python AI processing service.
- **🐳 Dockerized**: Fully containerized for one-click deployment and environment consistency.

## 🛠 Tech Stack
- **Backend**: `.NET 10` | `Entity Framework Core` | `SQL Server`
- **Frontend**: `React 18` | `TypeScript` | `Vite` | `Tailwind CSS`
- **AI/RAG**: `Python` | `LangChain` | `Qdrant Vector DB`
- **Infrastructure**: `Docker` | `JWT Authentication`

## 📁 Project Structure
- `/Controllers`: API endpoints for Auth, Documents, and Teams.
- `/Core`: Business logic, entities, and interfaces (Clean Architecture).
- `/Infrastructure`: Database persistence and external service implementations.
- `/frontend`: The React-based user interface.
- `/rag-service`: The Python engine for document embedding and retrieval.

## 📖 Detailed Documentation
For a deep dive into the architecture, "how it works," and the reasoning behind the technology choices, please refer to the detailed guides:

👉 **[Technical Guide (English)](README_EN.md)**
👉 **[Guide Technique (Français)](README_FR.md)**

## 🚀 Getting Started (Quick Start)
1. **Clone the repo**
2. **Run with Docker**:
   ```bash
   docker-compose up -d
   ```
3. **Access the app**:
   - Frontend: `http://localhost:5173`
   - Backend API: `http://localhost:5000/swagger`

---
*Developed as a demonstration of Multi-tenant architecture and Vector Search implementation.*
