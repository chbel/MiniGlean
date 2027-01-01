# Base de Connaissances Multi-Tenant avec RAG - Analyse Technique Approfondie

Ce projet est un système de base de connaissances professionnel conçu pour le multi-tenant, permettant à différentes organisations (tenants) de maintenir leurs propres ensembles de documents isolés et d'interagir avec eux via une interface de Chat propulsée par l'IA (RAG - Retrieval-Augmented Generation).

## 🚀 Présentation du Projet

Le système permet aux utilisateurs de télécharger des documents (PDF, DOCX, TXT), qui sont ensuite traités et stockés dans une base de données vectorielle. Les utilisateurs peuvent ensuite "discuter" avec ces documents, recevant des réponses basées spécifiquement sur le contenu de leurs fichiers téléchargés.

### 🛠 Stack Technique et Justifications

#### 1. Backend : .NET 10 (C#)
- **Pourquoi :** .NET 10 offre des performances de niveau entreprise, un typage fort et un excellent support pour les opérations asynchrones (async/await), ce qui est crucial lors du traitement de fichiers volumineux et de la communication avec des services d'IA.
- **Architecture :** Utilise le modèle de **Clean Architecture**. Cela sépare la logique métier (`Core`) de l'implémentation technique (`Infrastructure`), rendant le système plus facile à maintenir et à tester.

#### 2. Base de Données Relationnelle : SQL Server
- **Ce qu'elle stocke :** Les utilisateurs, les métadonnées des Tenants, les informations sur les documents (noms de fichiers, dates d'upload) et les relations Utilisateur-Tenant.
- **Pourquoi SQL Server :** Pour les données "structurées", une base de données relationnelle est la norme. Elle assure la **conformité ACID**, ce qui signifie que vos comptes utilisateurs et vos paramètres de tenant sont toujours cohérents et protégés contre la corruption.
- **Comment ça marche ici :** Elle gère le côté "Administratif". Quand vous vous connectez, SQL Server vérifie qui vous êtes et à quel `TenantId` vous appartenez.

#### 3. Base de Données Vectorielle : Qdrant
- **Ce qu'elle stocke :** Les "Embeddings" (représentations mathématiques de fragments de texte).
- **Pourquoi Qdrant :** Les bases de données classiques (comme SQL Server) sont douées pour trouver des correspondances exactes (ex: "Trouver le document où ID = 5"). Cependant, elles sont inefficaces pour trouver un "sens". Qdrant est une **Base de Données Vectorielle** conçue pour la **Recherche Sémantique**. Elle peut trouver du texte qui *signifie* la même chose que la question, même si les mots exacts sont différents.
- **Comment ça marche :** 
    - Le texte est converti en une liste de nombres (un vecteur).
    - Qdrant stocke ces vecteurs dans un espace à haute dimension.
    - Quand un utilisateur pose une question, Qdrant calcule la "distance" entre le vecteur de la question et les vecteurs des documents. Les vecteurs les "plus proches" sont les informations les plus pertinentes.

#### 4. Service RAG : Python (LangChain)
- **Pourquoi Python :** Python est l'écosystème roi de l'IA. Des bibliothèques comme LangChain, PyPDF et Sentence-Transformers sont nativement en Python, ce qui en fait le choix logique pour la couche "Intelligence".
- **Comment ça marche :** Il agit comme un pont. Il lit le fichier brut $\rightarrow$ le découpe en fragments $\rightarrow$ génère des vecteurs $\rightarrow$ les pousse dans Qdrant.

#### 5. Conteneurisation : Docker
- **Pourquoi Docker :** Ce projet a une architecture "polyglotte" complexe (C#, Python, SQL Server, Qdrant). L'installer manuellement serait un cauchemar de conflits de versions (ex: "Python 3.11 est requis mais vous avez la 3.9").
- **Comment ça marche :** Docker encapsule chaque composant dans une **Image**.
    - L'image `.NET` contient l'environnement d'exécution de l'API.
    - L'image `Python` contient toutes les bibliothèques d'IA.
    - L'image `Qdrant` est le moteur vectoriel pré-configuré.
    - Cela garantit que l'application fonctionne *exactement* de la même manière sur le PC de votre partenaire, le vôtre, ou un serveur cloud.

## ⚙️ Flux de Travail Détaillé (La vie d'un document)

### Phase 1 : Ingestion (Écriture en mémoire)
1. **Upload :** L'utilisateur télécharge `Manuel.pdf` via le frontend React $\rightarrow$ API .NET.
2. **Stockage :** L'API .NET enregistre le fichier et crée un enregistrement dans **SQL Server** (`DocumentID: 101, TenantID: 'Entreprise_A'`).
3. **Traitement :** Le **Service Python** récupère le fichier.
4. **Découpage (Chunking) :** Le service divise le PDF de 50 pages en 1 000 petits morceaux de 500 caractères chacun.
5. **Embedding :** Chaque morceau est envoyé à un modèle d'embedding qui transforme "La politique de l'entreprise est..." en `[0.12, -0.05, 0.88, ...]`.
6. **Indexation Vectorielle :** Ces vecteurs sont sauvegardés dans **Qdrant** sous la collection `Entreprise_A`.

### Phase 2 : Récupération (Poser une question)
1. **Question :** L'utilisateur demande : "Quelle est la politique de vacances ?"
2. **Vecteur de Requête :** Le service Python convertit cette question en vecteur.
3. **Recherche Sémantique :** Le service demande à **Qdrant** : *"Donne-moi les 3 vecteurs les plus similaires dans la collection 'Entreprise_A' à ce vecteur de question."*
4. **Assemblage du Contexte :** Qdrant renvoie le texte original associé à ces 3 vecteurs.
5. **Génération LLM :** Le système envoie les informations suivantes à l'IA :
   > "Tu es un assistant utile. Utilise uniquement le contexte suivant pour répondre : [Fragment 1], [Fragment 2], [Fragment 3]. Question : Quelle est la politique de vacances ?"
6. **Réponse Finale :** L'IA fournit une réponse précise basée sur l'original du document.

## 🏗 Tableau Récapitulatif

| Composant | Technologie | Rôle | Type de Données | Pourquoi ? |
| :--- | :--- | :--- | :--- | :--- |
| **API** | .NET 10 | Orchestration | Logique/Requêtes | Performance et Sécurité |
| **Frontend** | React | UI/UX | Entrées Utilisateur | SPA Moderne et Responsive |
| **DB Admin** | SQL Server | Gestion | Structurées/Relationnelles | Cohérence des données (ACID) |
| **DB Connaissances** | Qdrant | Recherche Sémantique | Non-structurées/Vecteurs | Trouver le "Sens" et non juste les "Mots" |
| **Moteur IA** | Python | Traitement | Embeddings/LLM | Meilleures bibliothèques d'IA |
| **Infrastructure**| Docker | Déploiement | Environnement | Portabilité et Isolation |
