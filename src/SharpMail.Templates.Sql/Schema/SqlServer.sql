-- Apply to the template database independently of the email audit database.
CREATE TABLE SharpMailTemplates
(
    TemplateKey nvarchar(450) NOT NULL PRIMARY KEY,
    Subject nvarchar(max) NOT NULL,
    HtmlBody nvarchar(max) NULL,
    TextBody nvarchar(max) NULL,
    CONSTRAINT CK_SharpMailTemplates_Body CHECK (HtmlBody IS NOT NULL OR TextBody IS NOT NULL)
);
