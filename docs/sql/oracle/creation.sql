-- =============================================================================
-- Sentier : création des tables, index et séquences (Oracle)
-- =============================================================================
-- Généré à partir de SchemaSentier.Creation(DialecteSentier.Oracle, options)
-- avec options.Prefixe = "AT" et options.Suffixe = "TAXE".
--
-- Pour un autre préfixe ou suffixe, remplacer « AT_ » et « _TAXE » dans les noms
-- d'objets ; ils doivent être identiques à ceux passés à l'enregistrement du moteur.
-- La table d'historique est créée même si HistoriqueActif est à false.
--
-- Base créée avec une version antérieure : voir montee-version.sql.
-- =============================================================================

-- -----------------------------------------------------------------------------
-- Instances de processus
-- -----------------------------------------------------------------------------
CREATE TABLE AT_INSTC_PROCS_TAXE (
    NO_SEQ_INSTC_PROCS      NUMBER(19) NOT NULL,
    ID_AFFA                 NUMBER(19) NOT NULL,
    CLE_CORREL              VARCHAR2(200) NOT NULL,
    CLE_DEFIN               VARCHAR2(200) NOT NULL,
    NO_SEQ_PARN_INSTC_PROCS NUMBER(19),
    ID_NOEUD_COUR           VARCHAR2(200) NOT NULL,
    TE_SEQ_INSTC_PROCS      VARCHAR2(10) NOT NULL,
    NOM_FIN                 VARCHAR2(200),
    TYP_ATTEN               VARCHAR2(10),
    REF_TACHE               NUMBER(19),
    DAT_ECHNC               TIMESTAMP,
    CLE_GROUP_CORREL_SIGNL  VARCHAR2(200),
    VAR_JSON                CLOB NOT NULL,
    NO_VERSI                NUMBER(10) NOT NULL,
    NO_EXECU                NUMBER(19) NOT NULL,
    LOGON_CREA              VARCHAR2(200),
    DH_CREA                 TIMESTAMP NOT NULL,
    DH_MODIF                TIMESTAMP NOT NULL,
    DH_FIN                  TIMESTAMP,
    CONSTRAINT PK_01_AT_INSTC_PROCS_TAXE PRIMARY KEY (NO_SEQ_INSTC_PROCS)
);

-- Une seule instance de tête par clé de corrélation ; les sous-processus, qui
-- partagent la clé de leur tête, sont exclus (l'expression vaut NULL pour eux).
CREATE UNIQUE INDEX IX_01_AT_INSTC_PROCS_TAXE ON AT_INSTC_PROCS_TAXE (CASE WHEN NO_SEQ_PARN_INSTC_PROCS IS NULL THEN CLE_CORREL END);

CREATE INDEX IX_02_AT_INSTC_PROCS_TAXE ON AT_INSTC_PROCS_TAXE (CLE_CORREL);

CREATE INDEX IX_03_AT_INSTC_PROCS_TAXE ON AT_INSTC_PROCS_TAXE (REF_TACHE);

CREATE INDEX IX_04_AT_INSTC_PROCS_TAXE ON AT_INSTC_PROCS_TAXE (TE_SEQ_INSTC_PROCS, TYP_ATTEN, DAT_ECHNC);

CREATE INDEX IX_05_AT_INSTC_PROCS_TAXE ON AT_INSTC_PROCS_TAXE (CLE_GROUP_CORREL_SIGNL);

-- -----------------------------------------------------------------------------
-- Historique des passages de nœuds
-- -----------------------------------------------------------------------------
CREATE TABLE AT_HIST_INSTC_PROCS_TAXE (
    NO_SEQ_HIST_INSTC_PROCS NUMBER(19) NOT NULL,
    NO_SEQ_INSTC_PROCS      NUMBER(19) NOT NULL,
    ID_NOEUD                VARCHAR2(200) NOT NULL,
    ID_EVEN                 VARCHAR2(10) NOT NULL,
    ID_CHEM                 VARCHAR2(200),
    LOGON                   VARCHAR2(200),
    DH_CREA                 TIMESTAMP NOT NULL,
    CONSTRAINT PK_01_AT_HIST_INSTC_PROCS_TAXE PRIMARY KEY (NO_SEQ_HIST_INSTC_PROCS)
);

CREATE INDEX IX_01_AT_HIST_INSTC_PROCS_TAXE ON AT_HIST_INSTC_PROCS_TAXE (NO_SEQ_INSTC_PROCS);

-- -----------------------------------------------------------------------------
-- Séquences (lues par NEXTVAL dans GetSequenceAsync)
-- -----------------------------------------------------------------------------
CREATE SEQUENCE AT_NO_SEQ_INSTC_PROCS_TAXE;

CREATE SEQUENCE AT_NO_SEQ_HIST_INSTC_PROCS_TAXE;
