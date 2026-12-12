using System;
using UnityEngine;

namespace Origem.HudMobile
{
    /// <summary>
    /// Um módulo do HUD mobile. Cada frente implementa um módulo em sua
    /// própria pasta e o marca com <see cref="HudModuleAttribute"/>; o
    /// HudBootstrap o descobre, instancia e chama <see cref="Build"/>.
    ///
    /// Contrato da classe:
    /// - Concreta, com construtor público sem parâmetros (o bootstrap usa
    ///   Activator.CreateInstance). O construtor não toca a cena nem tem
    ///   efeito colateral: todo o trabalho acontece no Build.
    /// - A instância pode ser descartada logo após o Build. Estado que
    ///   precise sobreviver (para idempotência, p.ex.) vive nos
    ///   componentes criados ou em referência estática guardada — nunca
    ///   só num campo de instância.
    /// </summary>
    public interface IHudModule
    {
        /// <summary>
        /// Constrói os elementos do módulo dentro do root (área segura da
        /// tela, âncoras 0..1), na main thread. O módulo cria apenas a
        /// própria subárvore: não destrói, reparenta nem redimensiona o
        /// root/canvas e não mexe na ordem dos irmãos dos outros módulos.
        ///
        /// Idempotente: chamadas repetidas — mesma instância ou instância
        /// nova, mesmo root ou root novo após o antigo ser destruído —
        /// deixam exatamente UMA cópia viva do módulo. Reusar/reparar a
        /// cópia existente ou substituí-la de forma síncrona são ambos
        /// válidos; duplicar GameObjects, componentes, assinaturas de
        /// evento ou singletons globais, não. Se o Build lançar no meio,
        /// o bootstrap limpa o que foi pendurado no root e tenta de novo
        /// depois: efeitos fora do root (DontDestroyOnLoad, estáticos)
        /// são responsabilidade do módulo deduplicar nesse retry.
        ///
        /// Sem alocação na repetição: se o módulo já está construído e
        /// vivo, o Build repetido é um no-op que retorna ANTES de alocar
        /// — sem coleções, LINQ, strings/logs, delegates novos nem buscas
        /// que alocam (GetComponentsInChildren, FindObjects*). A guarda é
        /// uma referência cacheada comparada com o null do Unity
        /// (destruído conta como ausente e libera a reconstrução).
        ///
        /// Root null/destruído: no-op, sem lançar e sem se marcar como
        /// construído — uma chamada posterior com root válido constrói.
        /// </summary>
        void Build(RectTransform root);
    }

    /// <summary>
    /// Marca uma classe como módulo do HUD; o HudBootstrap a instancia
    /// automaticamente. O atributo vale só para a classe marcada: não é
    /// herdado (subclasse sem atributo próprio não é descoberta, para
    /// não construir o mesmo módulo duas vezes) e não pode ser repetido.
    ///
    /// Ordem: os módulos constroem em ordem CRESCENTE de
    /// <see cref="Order"/>; quem constrói depois nasce depois na
    /// hierarquia, ou seja, desenha e recebe raycast por cima de quem
    /// veio antes (salvo reordenação explícita do próprio módulo). A
    /// ordem é de construção/empilhamento, não garantia de prioridade
    /// de Update ou de input. Valores devem ser ÚNICOS entre módulos —
    /// em empate a ordem relativa é indefinida e ninguém pode depender
    /// dela — e espaçados (passos de 5/10) para caber módulo novo sem
    /// renumerar os demais. O padrão <see cref="DefaultOrder"/> (0)
    /// constrói antes de todos os módulos atuais: só para fundo que
    /// deva ficar atrás de tudo.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class,
        AllowMultiple = false, Inherited = false)]
    public sealed class HudModuleAttribute : Attribute
    {
        public const int DefaultOrder = 0;

        public int Order { get; }

        public HudModuleAttribute(int order = DefaultOrder) { Order = order; }
    }
}
