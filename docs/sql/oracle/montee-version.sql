-- =============================================================================
-- Sentier : montée de version d'une base créée avec une version antérieure (Oracle)
-- =============================================================================
-- Préfixe "AT", suffixe "TAXE" : adapter comme dans creation.sql.
-- Ne pas passer sur une base créée avec creation.sql : les objets existent déjà.
-- =============================================================================

-- Groupe de corrélation des signaux, et son index.
ALTER TABLE AT_INSTC_PROCS_TAXE ADD (CLE_GROUP_CORREL_SIGNL VARCHAR2(200));

CREATE INDEX IX_05_AT_INSTC_PROCS_TAXE ON AT_INSTC_PROCS_TAXE (CLE_GROUP_CORREL_SIGNL);

-- Avant l'index unique : cette requête doit ne rien retourner. Chaque ligne est une
-- clé de corrélation portée par plusieurs instances de tête, à régler à la main.
SELECT CLE_CORREL, COUNT(*) AS NB_TETES
FROM AT_INSTC_PROCS_TAXE
WHERE NO_SEQ_PARN_INSTC_PROCS IS NULL
GROUP BY CLE_CORREL
HAVING COUNT(*) > 1;

-- Une seule instance de tête par clé de corrélation (échoue s'il reste des doublons).
CREATE UNIQUE INDEX IX_01_AT_INSTC_PROCS_TAXE ON AT_INSTC_PROCS_TAXE (CASE WHEN NO_SEQ_PARN_INSTC_PROCS IS NULL THEN CLE_CORREL END);

-- Numéro d'exécution, remis aux commandes et aux requêtes (ContexteSentier.NoExecution).
-- Les instances existantes partent de 0 : leur prochaine exécution prend le numéro 1.
ALTER TABLE AT_INSTC_PROCS_TAXE ADD (NO_EXECU NUMBER(19) DEFAULT 0 NOT NULL);
