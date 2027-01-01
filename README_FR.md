# Guide technique

## Vue d'ensemble

Une seule application ASP.NET Core sert le site et l'API, et PostgreSQL stocke toutes les données.

| Dossier | Contenu |
|---|---|
| `backend/src/MiniGlean.Api/Domain` | Entités |
| `.../Data` | Contexte de base de données, isolation des espaces, migrations |
| `.../Auth` | Sessions, rôles, invitations |
| `.../Documents` | Lecture, découpage et indexation des fichiers |
| `.../Chat` | Recherche hybride et agent de réponse |
| `.../Ai` | Client de l'hébergeur de modèles |
| `.../Controllers` | Points d'accès HTTP |
| `backend/tests` | Tests sur un vrai PostgreSQL |
| `frontend/src` | Site web |
| `tools` | Base de données locale et lanceur |

## Comment les espaces restent séparés

Tous les espaces de travail partagent les mêmes tables, et chaque ligne porte un `WorkspaceId`.

1. L'identifiant de l'espace se trouve dans le jeton d'accès signé. Le navigateur ne peut pas en choisir un autre. Le jeton est signé, pas chiffré : on peut lire son contenu, mais pas le modifier.
2. À chaque requête, l'API vérifie en base que l'utilisateur est toujours membre et charge son rôle. Un retrait prend donc effet immédiatement.
3. `AppDbContext` ajoute un filtre à chaque entité qui implémente `IWorkspaceOwned`. Une boucle s'en charge, donc une nouvelle entité ne peut pas être oubliée.
4. À l'enregistrement, les nouvelles lignes reçoivent l'espace courant, et modifier une ligne d'un autre espace déclenche une erreur.

## Sessions

- Le jeton d'accès dure 15 minutes et n'existe que dans la mémoire de la page.
- Le jeton de renouvellement est dans un cookie `HttpOnly`, `SameSite=Strict`. Il change à chaque usage, et seule son empreinte est stockée.
- Si un ancien jeton est réutilisé, toute la session prend fin, car il a pu être volé. Une réutilisation dans les 20 secondes est acceptée, car deux onglets peuvent se renouveler en même temps.

## Du fichier au texte consultable

1. Le fichier est contrôlé d'après son contenu réel, pas seulement son extension, puis stocké dans PostgreSQL.
2. Un service en arrière-plan prend le prochain document en attente. La file est la colonne `Status`, donc un redémarrage ne perd rien.
3. Le texte est extrait puis découpé en passages de 1 000 caractères au plus, avec 150 caractères de chevauchement pour ne pas couper une idée en deux.
4. `bge-m3` transforme chaque passage en 1 024 nombres qui représentent son sens.
5. Le modèle rédige un résumé et trois questions. Si cette étape échoue, le document reste consultable.

## De la question à la réponse

1. **Planifier.** Le modèle reformule la question en une à trois recherches autonomes, en s'appuyant sur la conversation.
2. **Chercher.** Chaque recherche se fait par le sens (distance cosinus) et par les mots (recherche plein texte de PostgreSQL). La fusion des rangs réciproques combine les listes.
3. **Vérifier** (recherche approfondie seulement). Le modèle juge si les passages suffisent et peut relancer une recherche, deux fois au plus.
4. **Répondre.** Le modèle répond uniquement à partir des passages numérotés et les cite. Le texte s'affiche au fil de l'écriture (server-sent events).

L'absence d'index vectoriel approché est voulue. Parcourir exactement un espace est rapide à cette échelle, alors qu'un index partagé peut manquer des résultats une fois filtré.

## Sécurité

- Les documents ne sont pas fiables : les consignes demandent au modèle d'ignorer les instructions qu'ils contiennent, et le site supprime les images des réponses. L'injection de consignes ne peut pas être totalement exclue, mais une réponse n'a accès qu'à l'espace de la personne qui pose la question.
- La connexion et les appels à l'IA sont limités en fréquence, et une politique de sécurité du contenu stricte est appliquée.
- Les secrets viennent de variables d'environnement. En production, l'application refuse de démarrer sans une clé `Jwt__Key` solide.

## Limites connues

- Le service d'indexation suppose une seule instance active.
- Les fichiers sont stockés dans la base, ce qui convient à de petites équipes. L'offre gratuite de Neon contient 1 Go par projet.
- Le quota gratuit de Cloudflare se renouvelle chaque jour. L'application prévient lorsqu'il est épuisé.
